using System.Net;
using System.Text;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Geo.Infrastructure;
using Dokoon.Modules.Geo.Infrastructure.Maps;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dokoon.Modules.Geo.Tests.Infrastructure;

/// <summary>Records every request and answers with a canned response.</summary>
public sealed class MapStub(HttpStatusCode status, string body) : HttpMessageHandler
{
    public List<HttpRequestMessage> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    }
}

/// <summary>
/// E3 T7 (owner decision 11): Neshan and Balad adapters. Neshan takes lat,lng; Balad takes lng,lat. Provider failures
/// become <see cref="MapErrors.Unavailable"/>, never a raw provider body.
/// </summary>
public sealed class MapProviderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly string Key = "k" + Guid.NewGuid().ToString("N"); // synthetic, built at run time
    private static readonly GeoPoint Azadi = GeoPoint.Create(35.6997, 51.3380).Value;
    private static readonly GeoPoint Tajrish = GeoPoint.Create(35.8045, 51.4339).Value;

    private const string NeshanReverseOk =
        """{"status":"OK","formatted_address":"Tehran, Azadi Sq","route_name":"Azadi","neighbourhood":"Azadi","city":"Tehran","state":"Tehran Province"}""";

    private const string BaladReverseOk =
        """{"formatted_address":"Tehran, Azadi Sq","components":[{"name":"Tehran","type":"city"},{"name":"Azadi","type":"neighborhood"},{"name":"Tehran Province","type":"province"},{"name":"Azadi St","type":"road"}]}""";

    private const string NeshanMatrixOk = """
        {"status":"Ok","origin_addresses":["a","b"],"destination_addresses":["c"],
         "rows":[{"elements":[{"status":"Ok","duration":{"value":900,"text":"15 min"},"distance":{"value":12000,"text":"12 km"}}]},
                 {"elements":[{"status":"NoRoute"}]}]}
        """;

    private static NeshanClient Neshan(MapStub stub, int maxCells = 100)
        => new(new HttpClient(stub), new NeshanOptions { ApiKey = Key, MaxMatrixCells = maxCells }, NullLogger<NeshanClient>.Instance);

    private static BaladClient Balad(MapStub stub)
        => new(new HttpClient(stub), new BaladOptions { ApiKey = Key }, NullLogger<BaladClient>.Instance);

    private static Dictionary<string, string> Query(HttpRequestMessage request)
        => QueryHelpers.ParseQuery(request.RequestUri!.Query).ToDictionary(p => p.Key, p => p.Value.ToString());

    [Fact]
    public async Task Neshan_reverse_sends_lat_then_lng_with_the_key_header()
    {
        var stub = new MapStub(HttpStatusCode.OK, NeshanReverseOk);

        var result = await Neshan(stub).ReverseAsync(Azadi, Ct);

        var request = stub.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe(HttpMethod.Get);
        request.RequestUri!.GetLeftPart(UriPartial.Path).ShouldBe("https://api.neshan.org/v5/reverse");
        Query(request).ShouldBe(new Dictionary<string, string> { ["lat"] = "35.6997", ["lng"] = "51.338" });
        request.Headers.GetValues("Api-Key").ShouldBe([Key]);
        request.RequestUri.ToString().ShouldNotContain(Key);
        result.Value.ShouldBe(new ReverseGeocodeResult("Tehran, Azadi Sq", "Tehran", "Azadi", "Tehran Province"));
    }

    [Fact]
    public async Task Balad_reverse_sends_lng_then_lat_with_a_bearer_key()
    {
        var stub = new MapStub(HttpStatusCode.OK, BaladReverseOk);

        var result = await Balad(stub).ReverseAsync(Azadi, Ct);

        var request = stub.Requests.ShouldHaveSingleItem();
        request.RequestUri!.GetLeftPart(UriPartial.Path).ShouldBe("https://reverse-geocoding.services.balad.ir/v1/");
        Query(request).ShouldBe(new Dictionary<string, string> { ["location"] = "51.338,35.6997" });
        request.Headers.Authorization!.Scheme.ShouldBe("Bearer");
        request.Headers.Authorization.Parameter.ShouldBe(Key);
        result.Value.ShouldBe(new ReverseGeocodeResult("Tehran, Azadi Sq", "Tehran", "Azadi", "Tehran Province"));
    }

    [Fact]
    public async Task Neshan_matrix_sends_lat_lng_pairs_joined_by_bars_and_reads_meters_and_seconds()
    {
        var stub = new MapStub(HttpStatusCode.OK, NeshanMatrixOk);

        var result = await Neshan(stub).MatrixAsync([Azadi, Tajrish], [Tajrish], TravelMode.Motorcycle, Ct);

        var request = stub.Requests.ShouldHaveSingleItem();
        request.RequestUri!.GetLeftPart(UriPartial.Path).ShouldBe("https://api.neshan.org/v1/distance-matrix");
        Query(request).ShouldBe(new Dictionary<string, string>
        {
            ["type"] = "motorcycle",
            ["origins"] = "35.6997,51.338|35.8045,51.4339",
            ["destinations"] = "35.8045,51.4339",
        });
        result.Value.Count.ShouldBe(2);
        result.Value[0].ShouldBe([new RouteLeg(12000, 900)]);
        result.Value[1].ShouldBe([null]);
    }

    [Fact]
    public async Task Coordinates_are_written_with_a_dot_whatever_the_culture()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        var culture = (System.Globalization.CultureInfo)System.Globalization.CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        System.Globalization.CultureInfo.CurrentCulture = culture;
        try
        {
            var stub = new MapStub(HttpStatusCode.OK, NeshanReverseOk);
            await Neshan(stub).ReverseAsync(Azadi, Ct);
            Query(stub.Requests.Single())["lat"].ShouldBe("35.6997");
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public async Task A_matrix_over_the_cell_limit_is_refused_without_a_call()
    {
        var stub = new MapStub(HttpStatusCode.OK, NeshanMatrixOk);

        var result = await Neshan(stub, maxCells: 1).MatrixAsync([Azadi, Tajrish], [Tajrish], TravelMode.Car, Ct);

        result.Error.ShouldBe(MapErrors.TooManyPoints);
        stub.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(480)] // bad key
    [InlineData(481)] // quota
    [InlineData(482)] // rate
    [InlineData(500)]
    public async Task Neshan_errors_become_unavailable_and_never_leak_the_body(int status)
    {
        var stub = new MapStub((HttpStatusCode)status, """{"status":"ERROR","code":480,"message":"secret provider detail"}""");

        var reverse = await Neshan(stub).ReverseAsync(Azadi, Ct);
        var matrix = await Neshan(stub).MatrixAsync([Azadi], [Tajrish], TravelMode.Car, Ct);

        reverse.Error.ShouldBe(MapErrors.Unavailable);
        matrix.Error.ShouldBe(MapErrors.Unavailable);
    }

    [Fact]
    public async Task Neshan_without_an_address_is_no_address()
    {
        var stub = new MapStub(HttpStatusCode.OK, """{"status":"OK","formatted_address":null}""");

        (await Neshan(stub).ReverseAsync(Azadi, Ct)).Error.ShouldBe(MapErrors.NoAddress);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "{}")]
    [InlineData(HttpStatusCode.TooManyRequests, "{}")]
    [InlineData(HttpStatusCode.OK, "not json")]
    public async Task Balad_errors_become_unavailable(HttpStatusCode status, string body)
        => (await Balad(new MapStub(status, body)).ReverseAsync(Azadi, Ct)).Error.ShouldBe(MapErrors.Unavailable);

    [Fact]
    public async Task Reverse_geocoding_falls_back_to_balad_when_neshan_is_unavailable()
    {
        var neshan = new MapStub(HttpStatusCode.InternalServerError, "{}");
        var balad = new MapStub(HttpStatusCode.OK, BaladReverseOk);
        var geocoder = new FallbackReverseGeocoder(Neshan(neshan), Balad(balad), new MapOptions { Enabled = true });

        var result = await geocoder.ReverseAsync(Azadi, Ct);

        result.Value.FormattedAddress.ShouldBe("Tehran, Azadi Sq");
        neshan.Requests.Count.ShouldBe(1);
        balad.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task No_address_from_neshan_is_final()
    {
        var neshan = new MapStub(HttpStatusCode.OK, """{"status":"OK","formatted_address":null}""");
        var balad = new MapStub(HttpStatusCode.OK, BaladReverseOk);
        var geocoder = new FallbackReverseGeocoder(Neshan(neshan), Balad(balad), new MapOptions { Enabled = true });

        (await geocoder.ReverseAsync(Azadi, Ct)).Error.ShouldBe(MapErrors.NoAddress);
        balad.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Disabled_maps_answer_unavailable_without_calling_anyone()
    {
        var neshan = new MapStub(HttpStatusCode.OK, NeshanReverseOk);
        var balad = new MapStub(HttpStatusCode.OK, BaladReverseOk);
        var geocoder = new FallbackReverseGeocoder(Neshan(neshan), Balad(balad), new MapOptions { Enabled = false });

        (await geocoder.ReverseAsync(Azadi, Ct)).Error.ShouldBe(MapErrors.Unavailable);
        neshan.Requests.ShouldBeEmpty();
        balad.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null, "b")]
    [InlineData("n", null)]
    public void Enabled_maps_need_both_keys(string? neshanKey, string? baladKey)
    {
        var result = new MapOptionsValidator().Validate(null, new MapOptions
        {
            Enabled = true,
            Neshan = new NeshanOptions { ApiKey = neshanKey },
            Balad = new BaladOptions { ApiKey = baladKey },
        });

        result.Failed.ShouldBeTrue();
    }

    [Fact]
    public void Disabled_maps_need_no_keys_and_http_base_urls_are_refused()
    {
        new MapOptionsValidator().Validate(null, new MapOptions { Enabled = false }).Succeeded.ShouldBeTrue();
        new MapOptionsValidator().Validate(null, new MapOptions
        {
            Enabled = true,
            Neshan = new NeshanOptions { ApiKey = "n", BaseUrl = "http://api.neshan.org" },
            Balad = new BaladOptions { ApiKey = "b" },
        }).Failed.ShouldBeTrue();
    }

    [Fact]
    public void The_geo_module_exposes_the_map_contracts()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Database:ConnectionString"] = "Host=localhost;Database=unused" })
            .Build();
        using var services = new ServiceCollection().AddLogging().AddGeoInfrastructure(configuration).BuildServiceProvider();

        services.GetRequiredService<IReverseGeocoder>().ShouldBeOfType<FallbackReverseGeocoder>();
        services.GetRequiredService<IRouteMatrix>().ShouldBeOfType<NeshanClient>();
    }
}
