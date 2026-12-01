using Dokoon.SharedKernel;
using Mediator;

namespace Dokoon.Modules.ModuleName.Application.GetModuleName;

public sealed record GetModuleNameQuery(string Id) : IQuery<Result<ModuleNameDto>>;

public sealed record ModuleNameDto(string Id);
