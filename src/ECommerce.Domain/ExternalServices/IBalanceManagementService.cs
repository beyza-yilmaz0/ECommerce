using ECommerce.Domain.Entities;

namespace ECommerce.Domain.ExternalServices;

public interface IBalanceManagementService
{
    Task<IEnumerable<Product>> GetProductsAsync();
    Task<BalanceInfo> GetBalanceAsync();
    Task<PreOrderResult> CreatePreOrderAsync(string orderId, decimal amount, string? idempotencyKey = null);
    Task<CompleteOrderResult> CompleteOrderAsync(string orderId);
    Task<CancelOrderResult> CancelOrderAsync(string orderId);
}

public record BalanceInfo(
    string UserId,
    decimal TotalBalance,
    decimal AvailableBalance,
    decimal BlockedBalance,
    string Currency,
    DateTime LastUpdated);

public record PreOrderResult(
    bool Success,
    string Message,
    string OrderId,
    decimal Amount,
    string Status,
    BalanceInfo UpdatedBalance);

public record CompleteOrderResult(
    bool Success,
    string Message,
    string OrderId,
    string Status,
    BalanceInfo UpdatedBalance);

public record CancelOrderResult(
    bool Success,
    string Message,
    string OrderId,
    string Status,
    BalanceInfo UpdatedBalance);
