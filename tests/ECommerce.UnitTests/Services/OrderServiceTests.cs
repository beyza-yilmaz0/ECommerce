using ECommerce.Application.DTOs.Requests;
using ECommerce.Application.Orders;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using ECommerce.Domain.Exceptions;
using ECommerce.Domain.ExternalServices;
using ECommerce.Domain.Repositories;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace ECommerce.UnitTests.Services;

public class OrderServiceTests
{
    private readonly Mock<IOrderRepository> _orderRepoMock;
    private readonly Mock<IBalanceManagementService> _balanceServiceMock;
    private readonly Mock<ILogger<OrderService>> _loggerMock;
    private readonly OrderService _sut;

    private readonly List<Product> _testProducts = new()
    {
        new Product { Id = "prod-1", Name = "Laptop", Price = 999.99m, Stock = 10, Currency = "USD", Category = "Electronics" },
        new Product { Id = "prod-2", Name = "Mouse", Price = 29.99m, Stock = 50, Currency = "USD", Category = "Accessories" },
        new Product { Id = "prod-3", Name = "Keyboard", Price = 79.99m, Stock = 0, Currency = "USD", Category = "Accessories" }
    };

    public OrderServiceTests()
    {
        _orderRepoMock = new Mock<IOrderRepository>();
        _balanceServiceMock = new Mock<IBalanceManagementService>();
        _loggerMock = new Mock<ILogger<OrderService>>();

        _balanceServiceMock.Setup(x => x.GetProductsAsync())
            .ReturnsAsync(_testProducts);

        _sut = new OrderService(
            _orderRepoMock.Object,
            _balanceServiceMock.Object,
            _loggerMock.Object);
    }

    #region CreateOrderAsync Tests

    [Fact]
    public async Task CreateOrderAsync_WithValidRequest_ShouldCreateOrderAndReserveFunds()
    {
        // Arrange
        var request = new CreateOrderRequest
        {
            Items = new List<OrderItemRequest>
            {
                new() { ProductId = "prod-1", Quantity = 1 },
                new() { ProductId = "prod-2", Quantity = 2 }
            }
        };

        var expectedAmount = 999.99m + (29.99m * 2); // 1059.97

        _balanceServiceMock.Setup(x => x.CreatePreOrderAsync(It.IsAny<string>(), expectedAmount, It.IsAny<string?>()))
            .ReturnsAsync(new PreOrderResult(true, "Funds reserved.", It.IsAny<string>(), expectedAmount, "blocked",
                new BalanceInfo("user-1", 5000, 3940.03m, expectedAmount, "USD", DateTime.UtcNow)));

        // Act
        var (order, isExisting) = await _sut.CreateOrderAsync(request);

        // Assert
        order.Should().NotBeNull();
        isExisting.Should().BeFalse();
        order.Status.Should().Be(OrderStatus.Reserved.ToString());
        order.Items.Should().HaveCount(2);
        order.TotalAmount.Should().Be(expectedAmount);

        _balanceServiceMock.Verify(x => x.CreatePreOrderAsync(It.IsAny<string>(), expectedAmount, It.IsAny<string?>()), Times.Once);
        _orderRepoMock.Verify(x => x.AddAsync(It.Is<Order>(o => o.Status == OrderStatus.Reserved)), Times.Once);
    }

    [Fact]
    public async Task CreateOrderAsync_WithSingleItem_ShouldCalculateTotalCorrectly()
    {
        // Arrange
        var request = new CreateOrderRequest
        {
            Items = new List<OrderItemRequest>
            {
                new() { ProductId = "prod-2", Quantity = 3 }
            }
        };

        var expectedAmount = 29.99m * 3; // 89.97

        _balanceServiceMock.Setup(x => x.CreatePreOrderAsync(It.IsAny<string>(), expectedAmount, It.IsAny<string?>()))
            .ReturnsAsync(new PreOrderResult(true, "Funds reserved.", "test-id", expectedAmount, "blocked",
                new BalanceInfo("user-1", 5000, 4910.03m, expectedAmount, "USD", DateTime.UtcNow)));

        // Act
        var (order, _) = await _sut.CreateOrderAsync(request);

        // Assert
        order.TotalAmount.Should().Be(expectedAmount);
        order.Items.Should().HaveCount(1);
        order.Items[0].ProductName.Should().Be("Mouse");
        order.Items[0].Quantity.Should().Be(3);
    }

    [Fact]
    public async Task CreateOrderAsync_WithInvalidProduct_ShouldThrowProductNotFoundException()
    {
        // Arrange
        var request = new CreateOrderRequest
        {
            Items = new List<OrderItemRequest>
            {
                new() { ProductId = "non-existent", Quantity = 1 }
            }
        };

        // Act & Assert
        await Assert.ThrowsAsync<ProductNotFoundException>(() => _sut.CreateOrderAsync(request));
    }

    [Fact]
    public async Task CreateOrderAsync_WithInsufficientStock_ShouldThrowInsufficientStockException()
    {
        // Arrange
        var request = new CreateOrderRequest
        {
            Items = new List<OrderItemRequest>
            {
                new() { ProductId = "prod-3", Quantity = 1 } // Stock is 0
            }
        };

        // Act & Assert
        var exception = await Assert.ThrowsAsync<InsufficientStockException>(
            () => _sut.CreateOrderAsync(request));
        exception.Message.Should().Contain("prod-3");
    }

    [Fact]
    public async Task CreateOrderAsync_WithQuantityExceedingStock_ShouldThrowInsufficientStockException()
    {
        // Arrange
        var request = new CreateOrderRequest
        {
            Items = new List<OrderItemRequest>
            {
                new() { ProductId = "prod-1", Quantity = 999 } // Stock is 10
            }
        };

        // Act & Assert
        var exception = await Assert.ThrowsAsync<InsufficientStockException>(
            () => _sut.CreateOrderAsync(request));
        exception.Message.Should().Contain("Requested: 999");
        exception.Message.Should().Contain("Available: 10");
    }

    [Fact]
    public async Task CreateOrderAsync_WhenPreOrderFails_ShouldSaveFailedOrderAndThrow()
    {
        // Arrange
        var request = new CreateOrderRequest
        {
            Items = new List<OrderItemRequest>
            {
                new() { ProductId = "prod-1", Quantity = 1 }
            }
        };

        _balanceServiceMock.Setup(x => x.CreatePreOrderAsync(It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<string?>()))
            .ReturnsAsync(new PreOrderResult(false, "Insufficient balance.", It.IsAny<string>(), 999.99m, "failed", default!));

        // Act & Assert
        await Assert.ThrowsAsync<InsufficientBalanceException>(() => _sut.CreateOrderAsync(request));

        _orderRepoMock.Verify(x => x.AddAsync(It.Is<Order>(o => o.Status == OrderStatus.Failed)), Times.Once);
    }

    [Fact]
    public async Task CreateOrderAsync_WhenExternalServiceThrows_ShouldSaveFailedOrderAndThrowExternalServiceException()
    {
        // Arrange
        var request = new CreateOrderRequest
        {
            Items = new List<OrderItemRequest>
            {
                new() { ProductId = "prod-1", Quantity = 1 }
            }
        };

        _balanceServiceMock.Setup(x => x.CreatePreOrderAsync(It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<string?>()))
            .ThrowsAsync(new HttpRequestException("Connection refused"));

        // Act & Assert
        var exception = await Assert.ThrowsAsync<ExternalServiceException>(
            () => _sut.CreateOrderAsync(request));
        exception.Message.Should().Contain("BalanceManagement");

        _orderRepoMock.Verify(x => x.AddAsync(It.Is<Order>(o =>
            o.Status == OrderStatus.Failed &&
            o.FailureReason!.Contains("Connection refused"))), Times.Once);
    }

    [Fact]
    public async Task CreateOrderAsync_WhenGetProductsFails_ShouldPropagateException()
    {
        // Arrange
        _balanceServiceMock.Setup(x => x.GetProductsAsync())
            .ThrowsAsync(new HttpRequestException("Service unavailable"));

        var request = new CreateOrderRequest
        {
            Items = new List<OrderItemRequest>
            {
                new() { ProductId = "prod-1", Quantity = 1 }
            }
        };

        // Act & Assert
        await Assert.ThrowsAsync<HttpRequestException>(() => _sut.CreateOrderAsync(request));
    }

    [Fact]
    public async Task CreateOrderAsync_ShouldAssignUniqueOrderId()
    {
        // Arrange
        var request = new CreateOrderRequest
        {
            Items = new List<OrderItemRequest>
            {
                new() { ProductId = "prod-2", Quantity = 1 }
            }
        };

        _balanceServiceMock.Setup(x => x.CreatePreOrderAsync(It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<string?>()))
            .ReturnsAsync(new PreOrderResult(true, "OK", "id", 29.99m, "blocked",
                new BalanceInfo("user-1", 5000, 4970.01m, 29.99m, "USD", DateTime.UtcNow)));

        // Act
        var (order, _) = await _sut.CreateOrderAsync(request);

        // Assert
        order.Id.Should().NotBeNullOrEmpty();
        Guid.TryParse(order.Id, out _).Should().BeTrue();
    }

    #endregion

    #region CompleteOrderAsync Tests

    [Fact]
    public async Task CompleteOrderAsync_WithReservedOrder_ShouldCompleteSuccessfully()
    {
        // Arrange
        var orderId = "order-123";
        var order = new Order
        {
            Id = orderId,
            Status = OrderStatus.Reserved,
            Items = new List<OrderItem>
            {
                new() { ProductId = "prod-1", ProductName = "Laptop", Quantity = 1, UnitPrice = 999.99m }
            }
        };

        _orderRepoMock.Setup(x => x.GetByIdAsync(orderId)).ReturnsAsync(order);
        _balanceServiceMock.Setup(x => x.CompleteOrderAsync(orderId))
            .ReturnsAsync(new CompleteOrderResult(true, "Order completed.", orderId, "completed",
                new BalanceInfo("user-1", 4000.01m, 4000.01m, 0, "USD", DateTime.UtcNow)));

        // Act
        var result = await _sut.CompleteOrderAsync(orderId);

        // Assert
        result.Should().NotBeNull();
        result.Status.Should().Be(OrderStatus.Completed.ToString());
        result.CompletedAt.Should().NotBeNull();

        _orderRepoMock.Verify(x => x.UpdateAsync(It.Is<Order>(o => o.Status == OrderStatus.Completed)), Times.Once);
    }

    [Fact]
    public async Task CompleteOrderAsync_WithNonExistentOrder_ShouldThrowOrderNotFoundException()
    {
        // Arrange
        _orderRepoMock.Setup(x => x.GetByIdAsync(It.IsAny<string>())).ReturnsAsync((Order?)null);

        // Act & Assert
        await Assert.ThrowsAsync<OrderNotFoundException>(() => _sut.CompleteOrderAsync("non-existent"));
    }

    [Fact]
    public async Task CompleteOrderAsync_WithCompletedOrder_ShouldReturnIdempotentResponse()
    {
        // Arrange
        var order = new Order { Id = "order-123", Status = OrderStatus.Completed };
        _orderRepoMock.Setup(x => x.GetByIdAsync("order-123")).ReturnsAsync(order);

        // Act
        var result = await _sut.CompleteOrderAsync("order-123");

        // Assert - should return existing order without throwing
        result.Should().NotBeNull();
        result.Status.Should().Be(OrderStatus.Completed.ToString());
    }

    [Fact]
    public async Task CompleteOrderAsync_WithPendingOrder_ShouldThrowInvalidOrderStateException()
    {
        // Arrange
        var order = new Order { Id = "order-456", Status = OrderStatus.Pending };
        _orderRepoMock.Setup(x => x.GetByIdAsync("order-456")).ReturnsAsync(order);

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOrderStateException>(() => _sut.CompleteOrderAsync("order-456"));
    }

    [Fact]
    public async Task CompleteOrderAsync_WithCancelledOrder_ShouldThrowInvalidOrderStateException()
    {
        // Arrange
        var order = new Order { Id = "order-789", Status = OrderStatus.Cancelled };
        _orderRepoMock.Setup(x => x.GetByIdAsync("order-789")).ReturnsAsync(order);

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOrderStateException>(() => _sut.CompleteOrderAsync("order-789"));
    }

    [Fact]
    public async Task CompleteOrderAsync_WhenExternalServiceFails_ShouldThrowExternalServiceException()
    {
        // Arrange
        var order = new Order { Id = "order-123", Status = OrderStatus.Reserved };
        _orderRepoMock.Setup(x => x.GetByIdAsync("order-123")).ReturnsAsync(order);
        _balanceServiceMock.Setup(x => x.CompleteOrderAsync("order-123"))
            .ThrowsAsync(new HttpRequestException("Timeout"));

        // Act & Assert
        var exception = await Assert.ThrowsAsync<ExternalServiceException>(
            () => _sut.CompleteOrderAsync("order-123"));
        exception.Message.Should().Contain("BalanceManagement");
    }

    [Fact]
    public async Task CompleteOrderAsync_WhenServiceReturnsFailure_ShouldThrowExternalServiceException()
    {
        // Arrange
        var order = new Order { Id = "order-123", Status = OrderStatus.Reserved };
        _orderRepoMock.Setup(x => x.GetByIdAsync("order-123")).ReturnsAsync(order);
        _balanceServiceMock.Setup(x => x.CompleteOrderAsync("order-123"))
            .ReturnsAsync(new CompleteOrderResult(false, "Pre-order not found.", "order-123", "failed", default!));

        // Act & Assert
        var exception = await Assert.ThrowsAsync<ExternalServiceException>(
            () => _sut.CompleteOrderAsync("order-123"));
        exception.Message.Should().Contain("Pre-order not found");
    }

    #endregion

    #region CancelOrderAsync Tests

    [Fact]
    public async Task CancelOrderAsync_WithReservedOrder_ShouldCancelSuccessfully()
    {
        // Arrange
        var orderId = "order-456";
        var order = new Order
        {
            Id = orderId,
            Status = OrderStatus.Reserved,
            Items = new List<OrderItem>
            {
                new() { ProductId = "prod-2", ProductName = "Mouse", Quantity = 1, UnitPrice = 29.99m }
            }
        };

        _orderRepoMock.Setup(x => x.GetByIdAsync(orderId)).ReturnsAsync(order);
        _balanceServiceMock.Setup(x => x.CancelOrderAsync(orderId))
            .ReturnsAsync(new CancelOrderResult(true, "Order cancelled.", orderId, "cancelled",
                new BalanceInfo("user-1", 5000, 5000, 0, "USD", DateTime.UtcNow)));

        // Act
        var result = await _sut.CancelOrderAsync(orderId);

        // Assert
        result.Status.Should().Be(OrderStatus.Cancelled.ToString());
        result.CancelledAt.Should().NotBeNull();
        _orderRepoMock.Verify(x => x.UpdateAsync(It.Is<Order>(o => o.Status == OrderStatus.Cancelled)), Times.Once);
    }

    [Fact]
    public async Task CancelOrderAsync_WithNonExistentOrder_ShouldThrowOrderNotFoundException()
    {
        // Arrange
        _orderRepoMock.Setup(x => x.GetByIdAsync(It.IsAny<string>())).ReturnsAsync((Order?)null);

        // Act & Assert
        await Assert.ThrowsAsync<OrderNotFoundException>(() => _sut.CancelOrderAsync("non-existent"));
    }

    [Fact]
    public async Task CancelOrderAsync_WithCompletedOrder_ShouldThrowInvalidOrderStateException()
    {
        // Arrange
        var order = new Order { Id = "order-completed", Status = OrderStatus.Completed };
        _orderRepoMock.Setup(x => x.GetByIdAsync("order-completed")).ReturnsAsync(order);

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOrderStateException>(() => _sut.CancelOrderAsync("order-completed"));
    }

    [Fact]
    public async Task CancelOrderAsync_WhenExternalServiceFails_ShouldThrowExternalServiceException()
    {
        // Arrange
        var order = new Order { Id = "order-456", Status = OrderStatus.Reserved };
        _orderRepoMock.Setup(x => x.GetByIdAsync("order-456")).ReturnsAsync(order);
        _balanceServiceMock.Setup(x => x.CancelOrderAsync("order-456"))
            .ThrowsAsync(new HttpRequestException("Connection refused"));

        // Act & Assert
        var exception = await Assert.ThrowsAsync<ExternalServiceException>(
            () => _sut.CancelOrderAsync("order-456"));
        exception.Message.Should().Contain("BalanceManagement");
    }

    [Fact]
    public async Task CancelOrderAsync_WhenServiceReturnsFailure_ShouldThrowExternalServiceException()
    {
        // Arrange
        var order = new Order { Id = "order-456", Status = OrderStatus.Reserved };
        _orderRepoMock.Setup(x => x.GetByIdAsync("order-456")).ReturnsAsync(order);
        _balanceServiceMock.Setup(x => x.CancelOrderAsync("order-456"))
            .ReturnsAsync(new CancelOrderResult(false, "Pre-order not found.", "order-456", "failed", default!));

        // Act & Assert
        await Assert.ThrowsAsync<ExternalServiceException>(() => _sut.CancelOrderAsync("order-456"));
    }

    #endregion

    #region GetOrderAsync Tests

    [Fact]
    public async Task GetOrderAsync_WithExistingOrder_ShouldReturnOrder()
    {
        // Arrange
        var order = new Order
        {
            Id = "order-123",
            Status = OrderStatus.Reserved,
            Items = new List<OrderItem>
            {
                new() { ProductId = "prod-1", ProductName = "Laptop", Quantity = 1, UnitPrice = 999.99m }
            }
        };
        _orderRepoMock.Setup(x => x.GetByIdAsync("order-123")).ReturnsAsync(order);

        // Act
        var result = await _sut.GetOrderAsync("order-123");

        // Assert
        result.Should().NotBeNull();
        result!.Id.Should().Be("order-123");
    }

    [Fact]
    public async Task GetOrderAsync_WithNonExistentOrder_ShouldReturnNull()
    {
        // Arrange
        _orderRepoMock.Setup(x => x.GetByIdAsync(It.IsAny<string>())).ReturnsAsync((Order?)null);

        // Act
        var result = await _sut.GetOrderAsync("non-existent");

        // Assert
        result.Should().BeNull();
    }

    #endregion

    #region GetAllOrdersAsync Tests

    [Fact]
    public async Task GetAllOrdersAsync_ShouldReturnAllOrders()
    {
        // Arrange
        var orders = new List<Order>
        {
            new() { Id = "order-1", Status = OrderStatus.Reserved },
            new() { Id = "order-2", Status = OrderStatus.Completed }
        };
        _orderRepoMock.Setup(x => x.GetAllAsync()).ReturnsAsync(orders);

        // Act
        var result = (await _sut.GetAllOrdersAsync()).ToList();

        // Assert
        result.Should().HaveCount(2);
    }

    [Fact]
    public async Task GetAllOrdersAsync_WhenEmpty_ShouldReturnEmptyList()
    {
        // Arrange
        _orderRepoMock.Setup(x => x.GetAllAsync()).ReturnsAsync(Enumerable.Empty<Order>());

        // Act
        var result = await _sut.GetAllOrdersAsync();

        // Assert
        result.Should().BeEmpty();
    }

    #endregion
}
