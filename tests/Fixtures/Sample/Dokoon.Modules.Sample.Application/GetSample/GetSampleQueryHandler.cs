using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.Sample.Application.GetSample;

public sealed class GetSampleQueryHandler : IQueryHandler<GetSampleQuery, Result<SampleDto>>
{
    public ValueTask<Result<SampleDto>> Handle(GetSampleQuery query, CancellationToken cancellationToken)
        => ValueTask.FromResult(Result<SampleDto>.Success(new SampleDto(query.Id)));
}
