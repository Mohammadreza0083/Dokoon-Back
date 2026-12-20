namespace Dokoon.Modules.Customers.Contracts;

/// <summary>Checks customer restrictions at the point of placing a new order.</summary>
public interface ICustomerOrderAccess
{
    Task<bool> CanPlaceOrderAsync(Guid userId, CancellationToken ct);
}
