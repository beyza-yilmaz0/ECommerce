using System.ComponentModel.DataAnnotations;

namespace ECommerce.Application.DTOs.Requests;

public class CreateOrderRequest
{
    public List<OrderItemRequest> Items { get; set; } = new();
    public string? IdempotencyKey { get; set; }
}

public class OrderItemRequest
{
    public string ProductId { get; set; } = string.Empty;
    public int Quantity { get; set; }
}
