using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.ModuleName.Application.GetModuleName;

public sealed class GetModuleNameQueryHandler : IQueryHandler<GetModuleNameQuery, Result<ModuleNameDto>>
{
    public ValueTask<Result<ModuleNameDto>> Handle(GetModuleNameQuery query, CancellationToken cancellationToken)
        => ValueTask.FromResult(Result<ModuleNameDto>.Success(new ModuleNameDto(query.Id)));
}
