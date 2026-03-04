using ECommerce.Domain.Enums;
using ECommerce.Domain.Exceptions;

namespace ECommerce.Domain.Entities;

public class Order
{
    public string Id { get; set; } = string.Empty;
    public List<OrderItem> Items { get; set; } = new();
    public decimal TotalAmount => Items.Sum(i => i.TotalPrice);
    public OrderStatus Status { get; set; } = OrderStatus.Pending;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? FailureReason { get; set; }
    public string? IdempotencyKey { get; set; }

    public void MarkAsReserved()
    {   
        EnsureStatus(OrderStatus.Pending);
        Status = OrderStatus.Reserved;
    }

    public void MarkAsCompleted()
    {
        EnsureStatus(OrderStatus.Reserved);
        Status = OrderStatus.Completed;
        CompletedAt = DateTime.UtcNow;
    }

    public void MarkAsCancelled()
    {
        EnsureStatus(OrderStatus.Reserved);
        Status = OrderStatus.Cancelled;
        CancelledAt = DateTime.UtcNow;
    }

    public void MarkAsFailed(string reason)
    {
        Status = OrderStatus.Failed;
        FailureReason = reason;
    }

    private void EnsureStatus(OrderStatus expected)
    {
        if (Status != expected)
            throw new InvalidOrderStateException(Id, Status.ToString(), expected.ToString());
    }
}
