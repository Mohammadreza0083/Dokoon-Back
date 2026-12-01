using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Sample.Application.GetSample;

public sealed record GetSampleQuery(string Id) : IQuery<Result<SampleDto>>;

public sealed record SampleDto(string Id);
