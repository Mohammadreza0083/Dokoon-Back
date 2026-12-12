// TDD skeleton (E7)
namespace Dokoon.Modules.Dispatch.Application.Active;


public sealed record ActiveOrderItemDto(Guid Id, int Q, string Name, string? Opt);

public sealed record ActiveOrderDto(Guid Id, int No, string Stage, string Rest, string RestAddress, string RestPhone,
    string Cust, string CustAddress, string CustPhone, string? Note, IReadOnlyList<ActiveOrderItemDto> Items,
    bool Cash, long Due, long Earn);
