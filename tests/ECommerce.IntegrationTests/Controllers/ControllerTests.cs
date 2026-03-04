using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ECommerce.Application.DTOs.Requests;
using ECommerce.Application.DTOs.Responses;
using ECommerce.Domain.Exceptions;
using ECommerce.Domain.ExternalServices;
using FluentAssertions;
using Moq;
using Xunit;

namespace ECommerce.IntegrationTests.Controllers;

public class ProductsControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;

    public ProductsControllerTests(CustomWebApplicationFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task GetProducts_ShouldReturn200WithProducts()
    {
        // Act
        var response = await _client.GetAsync("/api/products");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var content = await response.Content.ReadAsStringAsync();
        content.Should().Contain("Laptop");
        content.Should().Contain("Mouse");
        content.Should().Contain("Keyboard");
    }

    [Fact]
    public async Task GetProducts_ShouldReturnCorrectStructure()
    {
        // Act
        var response = await _client.GetAsync("/api/products");
        var content = await response.Content.ReadFromJsonAsync<ApiResponse<List<ProductResponse>>>(
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        // Assert
        content.Should().NotBeNull();
        content!.Success.Should().BeTrue();
        content.Data.Should().HaveCount(3);
        content.Data![0].Price.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task GetProducts_ShouldReturnJsonContentType()
    {
        // Act
        var response = await _client.GetAsync("/api/products");

        // Assert
        response.Content.Headers.ContentType?.MediaType.Should().Be("application/json");
    }
}

public class OrdersControllerTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly HttpClient _client;
    private readonly CustomWebApplicationFactory _factory;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public OrdersControllerTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();
    }

    #region CreateOrder Tests

    [Fact]
    public async Task CreateOrder_WithValidRequest_ShouldReturn201()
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

        // Act
        var response = await _client.PostAsJsonAsync("/api/orders/create", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var content = await response.Content.ReadAsStringAsync();
        content.Should().Contain("Reserved");
    }

    [Fact]
    public async Task CreateOrder_WithEmptyItems_ShouldReturn400()
    {
        // Arrange
        var request = new CreateOrderRequest { Items = new List<OrderItemRequest>() };

        // Act
        var response = await _client.PostAsJsonAsync("/api/orders/create", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CreateOrder_WithInvalidQuantity_ShouldReturn400()
    {
        // Arrange
        var request = new CreateOrderRequest
        {
            Items = new List<OrderItemRequest>
            {
                new() { ProductId = "prod-1", Quantity = 0 }
            }
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/orders/create", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CreateOrder_WithNonExistentProduct_ShouldReturn404()
    {
        // Arrange
        var request = new CreateOrderRequest
        {
            Items = new List<OrderItemRequest>
            {
                new() { ProductId = "non-existent", Quantity = 1 }
            }
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/orders/create", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task CreateOrder_WithInsufficientStock_ShouldReturn400()
    {
        // Arrange
        var request = new CreateOrderRequest
        {
            Items = new List<OrderItemRequest>
            {
                new() { ProductId = "prod-3", Quantity = 1 } // Stock is 0
            }
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/orders/create", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CreateOrder_WithDuplicateProductIds_ShouldReturn400()
    {
        // Arrange
        var request = new CreateOrderRequest
        {
            Items = new List<OrderItemRequest>
            {
                new() { ProductId = "prod-1", Quantity = 1 },
                new() { ProductId = "prod-1", Quantity = 2 }
            }
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/orders/create", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var content = await response.Content.ReadAsStringAsync();
        content.Should().Contain("Duplicate");
    }

    [Fact]
    public async Task CreateOrder_WithNegativeQuantity_ShouldReturn400()
    {
        // Arrange
        var request = new CreateOrderRequest
        {
            Items = new List<OrderItemRequest>
            {
                new() { ProductId = "prod-1", Quantity = -1 }
            }
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/orders/create", request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task CreateOrder_ShouldReturnOrderWithCorrectTotalAmount()
    {
        // Arrange
        var request = new CreateOrderRequest
        {
            Items = new List<OrderItemRequest>
            {
                new() { ProductId = "prod-2", Quantity = 3 }
            }
        };

        // Act
        var response = await _client.PostAsJsonAsync("/api/orders/create", request);
        var content = await response.Content.ReadFromJsonAsync<ApiResponse<OrderResponse>>(JsonOptions);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        content!.Data!.TotalAmount.Should().Be(89.97m);
    }

    #endregion

    #region CompleteOrder Tests

    [Fact]
    public async Task CompleteOrder_WithNonExistentOrder_ShouldReturn404()
    {
        // Act
        var response = await _client.PostAsync("/api/orders/non-existent/complete", null);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task FullOrderFlow_CreateAndComplete_ShouldSucceed()
    {
        // Arrange - Create order
        var createRequest = new CreateOrderRequest
        {
            Items = new List<OrderItemRequest>
            {
                new() { ProductId = "prod-2", Quantity = 1 }
            }
        };

        // Act - Create
        var createResponse = await _client.PostAsJsonAsync("/api/orders/create", createRequest);
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);

        var createContent = await createResponse.Content.ReadAsStringAsync();
        var createResult = JsonSerializer.Deserialize<ApiResponse<OrderResponse>>(createContent, JsonOptions);
        var orderId = createResult?.Data?.Id;
        orderId.Should().NotBeNullOrEmpty();

        // Act - Complete
        var completeResponse = await _client.PostAsync($"/api/orders/{orderId}/complete", null);

        // Assert
        completeResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var completeContent = await completeResponse.Content.ReadAsStringAsync();
        completeContent.Should().Contain("Completed");
    }

    #endregion

    #region CancelOrder Tests

    [Fact]
    public async Task CancelOrder_WithNonExistentOrder_ShouldReturn404()
    {
        // Act
        var response = await _client.PostAsync("/api/orders/non-existent/cancel", null);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task FullOrderFlow_CreateAndCancel_ShouldSucceed()
    {
        // Arrange - Create order
        var createRequest = new CreateOrderRequest
        {
            Items = new List<OrderItemRequest>
            {
                new() { ProductId = "prod-2", Quantity = 1 }
            }
        };

        // Act - Create
        var createResponse = await _client.PostAsJsonAsync("/api/orders/create", createRequest);
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);

        var createContent = await createResponse.Content.ReadFromJsonAsync<ApiResponse<OrderResponse>>(JsonOptions);
        var orderId = createContent?.Data?.Id;

        // Act - Cancel
        var cancelResponse = await _client.PostAsync($"/api/orders/{orderId}/cancel", null);

        // Assert
        cancelResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var cancelContent = await cancelResponse.Content.ReadAsStringAsync();
        cancelContent.Should().Contain("Cancelled");
    }

    [Fact]
    public async Task CompleteOrder_AfterCancel_ShouldReturn400()
    {
        // Arrange - Create order
        var createRequest = new CreateOrderRequest
        {
            Items = new List<OrderItemRequest>
            {
                new() { ProductId = "prod-2", Quantity = 1 }
            }
        };

        var createResponse = await _client.PostAsJsonAsync("/api/orders/create", createRequest);
        var createContent = await createResponse.Content.ReadFromJsonAsync<ApiResponse<OrderResponse>>(JsonOptions);
        var orderId = createContent?.Data?.Id;

        // Cancel first
        await _client.PostAsync($"/api/orders/{orderId}/cancel", null);

        // Act - Try to complete
        var completeResponse = await _client.PostAsync($"/api/orders/{orderId}/complete", null);

        // Assert
        completeResponse.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    #endregion

    #region GetOrder Tests

    [Fact]
    public async Task GetOrder_AfterCreation_ShouldReturnOrder()
    {
        // Arrange - Create order
        var createRequest = new CreateOrderRequest
        {
            Items = new List<OrderItemRequest>
            {
                new() { ProductId = "prod-1", Quantity = 1 }
            }
        };

        var createResponse = await _client.PostAsJsonAsync("/api/orders/create", createRequest);
        var createContent = await createResponse.Content.ReadFromJsonAsync<ApiResponse<OrderResponse>>(JsonOptions);
        var orderId = createContent?.Data?.Id;

        // Act
        var getResponse = await _client.GetAsync($"/api/orders/{orderId}");

        // Assert
        getResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        var getContent = await getResponse.Content.ReadAsStringAsync();
        getContent.Should().Contain(orderId);
    }

    [Fact]
    public async Task GetOrder_WithNonExistentId_ShouldReturn404()
    {
        // Act
        var response = await _client.GetAsync("/api/orders/non-existent-id");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    #endregion

    #region GetAllOrders Tests

    [Fact]
    public async Task GetAllOrders_ShouldReturn200()
    {
        // Act
        var response = await _client.GetAsync("/api/orders");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    #endregion

    #region Health Check Tests

    [Fact]
    public async Task HealthCheck_Live_ShouldReturn200()
    {
        // Act
        var response = await _client.GetAsync("/health/live");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    #endregion

    #region Security Headers Tests

    [Fact]
    public async Task Response_ShouldContainSecurityHeaders()
    {
        // Act
        var response = await _client.GetAsync("/api/products");

        // Assert
        response.Headers.Should().ContainKey("X-Content-Type-Options");
        response.Headers.GetValues("X-Content-Type-Options").Should().Contain("nosniff");
    }

    [Fact]
    public async Task Response_ShouldContainCorrelationId()
    {
        // Act
        var response = await _client.GetAsync("/api/products");

        // Assert
        response.Headers.Should().ContainKey("X-Correlation-Id");
    }

    #endregion
}
