using ECommerce.Application.Products;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Exceptions;
using ECommerce.Domain.ExternalServices;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace ECommerce.UnitTests.Services;

public class ProductServiceTests
{
    private readonly Mock<IBalanceManagementService> _balanceServiceMock;
    private readonly Mock<ILogger<ProductService>> _loggerMock;
    private readonly ProductService _sut;

    public ProductServiceTests()
    {
        _balanceServiceMock = new Mock<IBalanceManagementService>();
        _loggerMock = new Mock<ILogger<ProductService>>();
        _sut = new ProductService(_balanceServiceMock.Object, _loggerMock.Object);
    }

    [Fact]
    public async Task GetProductsAsync_ShouldReturnMappedProducts()
    {
        // Arrange
        var products = new List<Product>
        {
            new() { Id = "1", Name = "Laptop", Price = 999.99m, Stock = 10, Currency = "USD", Category = "Electronics", Description = "A laptop" },
            new() { Id = "2", Name = "Mouse", Price = 29.99m, Stock = 50, Currency = "USD", Category = "Accessories", Description = "A mouse" }
        };

        _balanceServiceMock.Setup(x => x.GetProductsAsync()).ReturnsAsync(products);

        // Act
        var result = (await _sut.GetProductsAsync()).ToList();

        // Assert
        result.Should().HaveCount(2);
        result[0].Id.Should().Be("1");
        result[0].Name.Should().Be("Laptop");
        result[0].Price.Should().Be(999.99m);
        result[0].Currency.Should().Be("USD");
        result[0].Category.Should().Be("Electronics");
        result[0].Description.Should().Be("A laptop");
        result[0].Stock.Should().Be(10);
        result[1].Id.Should().Be("2");
        result[1].Name.Should().Be("Mouse");
    }

    [Fact]
    public async Task GetProductsAsync_WhenServiceFails_ShouldPropagateException()
    {
        // Arrange
        _balanceServiceMock.Setup(x => x.GetProductsAsync())
            .ThrowsAsync(new ExternalServiceException("BalanceManagement", "Service unavailable"));

        // Act & Assert
        await Assert.ThrowsAsync<ExternalServiceException>(() => _sut.GetProductsAsync());
    }

    [Fact]
    public async Task GetProductsAsync_WhenNoProducts_ShouldReturnEmptyList()
    {
        // Arrange
        _balanceServiceMock.Setup(x => x.GetProductsAsync())
            .ReturnsAsync(Enumerable.Empty<Product>());

        // Act
        var result = await _sut.GetProductsAsync();

        // Assert
        result.Should().BeEmpty();
    }

    [Fact]
    public async Task GetProductsAsync_WhenHttpRequestFails_ShouldPropagateHttpRequestException()
    {
        // Arrange
        _balanceServiceMock.Setup(x => x.GetProductsAsync())
            .ThrowsAsync(new HttpRequestException("Network error"));

        // Act & Assert
        await Assert.ThrowsAsync<HttpRequestException>(() => _sut.GetProductsAsync());
    }

    [Fact]
    public async Task GetProductsAsync_WhenTimeout_ShouldPropagateTaskCanceledException()
    {
        // Arrange
        _balanceServiceMock.Setup(x => x.GetProductsAsync())
            .ThrowsAsync(new TaskCanceledException("Request timed out"));

        // Act & Assert
        await Assert.ThrowsAsync<TaskCanceledException>(() => _sut.GetProductsAsync());
    }
}
