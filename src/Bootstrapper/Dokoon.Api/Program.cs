var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

app.Run();

/// <summary>Entry point, public so the HTTP tests can host the application.</summary>
public partial class Program;
