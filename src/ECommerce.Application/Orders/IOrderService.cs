using ECommerce.Application.DTOs.Requests;
using ECommerce.Application.DTOs.Responses;

namespace ECommerce.Application.Orders;

public interface IOrderService
{
    Task<(OrderResponse Order, bool IsExisting)> CreateOrderAsync(CreateOrderRequest request);
    Task<OrderResponse> CompleteOrderAsync(string orderId);
    Task<OrderResponse> CancelOrderAsync(string orderId);
    Task<OrderResponse?> GetOrderAsync(string orderId);
    Task<IEnumerable<OrderResponse>> GetAllOrdersAsync();
}
