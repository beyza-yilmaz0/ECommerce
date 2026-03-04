using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using ECommerce.Domain.Exceptions;
using FluentAssertions;
using Xunit;

namespace ECommerce.UnitTests.Domain;

public class OrderEntityTests
{
    [Fact]
    public void MarkAsReserved_WhenPending_ShouldTransitionToReserved()
    {
        // Arrange
        var order = new Order { Id = "test-1", Status = OrderStatus.Pending };

        // Act
        order.MarkAsReserved();

        // Assert
        order.Status.Should().Be(OrderStatus.Reserved);
    }

    [Fact]
    public void MarkAsReserved_WhenNotPending_ShouldThrowInvalidOrderStateException()
    {
        // Arrange
        var order = new Order { Id = "test-1", Status = OrderStatus.Reserved };

        // Act & Assert
        Assert.Throws<InvalidOrderStateException>(() => order.MarkAsReserved());
    }

    [Fact]
    public void MarkAsCompleted_WhenReserved_ShouldTransitionToCompleted()
    {
        // Arrange
        var order = new Order { Id = "test-1", Status = OrderStatus.Reserved };

        // Act
        order.MarkAsCompleted();

        // Assert
        order.Status.Should().Be(OrderStatus.Completed);
        order.CompletedAt.Should().NotBeNull();
        order.CompletedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void MarkAsCompleted_WhenPending_ShouldThrow()
    {
        var order = new Order { Id = "test-1", Status = OrderStatus.Pending };
        Assert.Throws<InvalidOrderStateException>(() => order.MarkAsCompleted());
    }

    [Fact]
    public void MarkAsCancelled_WhenReserved_ShouldTransitionToCancelled()
    {
        // Arrange
        var order = new Order { Id = "test-1", Status = OrderStatus.Reserved };

        // Act
        order.MarkAsCancelled();

        // Assert
        order.Status.Should().Be(OrderStatus.Cancelled);
        order.CancelledAt.Should().NotBeNull();
        order.CancelledAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void MarkAsCancelled_WhenCompleted_ShouldThrow()
    {
        var order = new Order { Id = "test-1", Status = OrderStatus.Completed };
        Assert.Throws<InvalidOrderStateException>(() => order.MarkAsCancelled());
    }

    [Fact]
    public void MarkAsFailed_ShouldSetFailureReasonAndStatus()
    {
        // Arrange
        var order = new Order { Id = "test-1", Status = OrderStatus.Pending };

        // Act
        order.MarkAsFailed("Payment service error");

        // Assert
        order.Status.Should().Be(OrderStatus.Failed);
        order.FailureReason.Should().Be("Payment service error");
    }

    [Fact]
    public void TotalAmount_ShouldSumItemTotalPrices()
    {
        // Arrange
        var order = new Order
        {
            Items = new List<OrderItem>
            {
                new() { UnitPrice = 100, Quantity = 2 }, // 200
                new() { UnitPrice = 50, Quantity = 3 }   // 150
            }
        };

        // Assert
        order.TotalAmount.Should().Be(350);
    }

    [Fact]
    public void TotalAmount_WithNoItems_ShouldBeZero()
    {
        var order = new Order();
        order.TotalAmount.Should().Be(0);
    }
}

public class ProductEntityTests
{
    [Theory]
    [InlineData(10, 5, true)]
    [InlineData(10, 10, true)]
    [InlineData(10, 11, false)]
    [InlineData(0, 1, false)]
    public void IsInStock_ShouldReturnCorrectResult(int stock, int requested, bool expected)
    {
        var product = new Product { Stock = stock };
        product.IsInStock(requested).Should().Be(expected);
    }
}

public class OrderItemEntityTests
{
    [Fact]
    public void TotalPrice_ShouldCalculateCorrectly()
    {
        var item = new OrderItem { UnitPrice = 29.99m, Quantity = 3 };
        item.TotalPrice.Should().Be(89.97m);
    }
}
