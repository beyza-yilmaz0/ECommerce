
using ECommerce.Domain.Entities;
using ECommerce.Domain.ExternalServices;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace ECommerce.IntegrationTests;

public class CustomWebApplicationFactory : WebApplicationFactory<Program>
{
    public Mock<IBalanceManagementService> BalanceServiceMock { get; } = new();

    public CustomWebApplicationFactory()
    {
        SetupDefaultMocks();
    }

    private void SetupDefaultMocks()
    {
        // Setup default product responses
        BalanceServiceMock.Setup(x => x.GetProductsAsync())
            .ReturnsAsync(new List<Product>
            {
                new() { Id = "prod-1", Name = "Laptop", Price = 999.99m, Stock = 10, Currency = "USD", Category = "Electronics", Description = "High-performance laptop" },
                new() { Id = "prod-2", Name = "Mouse", Price = 29.99m, Stock = 50, Currency = "USD", Category = "Accessories", Description = "Wireless mouse" },
                new() { Id = "prod-3", Name = "Keyboard", Price = 79.99m, Stock = 0, Currency = "USD", Category = "Accessories", Description = "Mechanical keyboard" }
            });

        // Setup default preorder response
        BalanceServiceMock.Setup(x => x.CreatePreOrderAsync(It.IsAny<string>(), It.IsAny<decimal>(), It.IsAny<string?>()))
            .ReturnsAsync((string orderId, decimal amount, string? idempotencyKey) =>
                new PreOrderResult(true, "Funds reserved.", orderId, amount, "blocked",
                    new BalanceInfo("user-1", 5000, 5000 - amount, amount, "USD", DateTime.UtcNow)));

        // Setup default complete response
        BalanceServiceMock.Setup(x => x.CompleteOrderAsync(It.IsAny<string>()))
            .ReturnsAsync((string orderId) =>
                new CompleteOrderResult(true, "Order completed.", orderId, "completed",
                    new BalanceInfo("user-1", 4000, 4000, 0, "USD", DateTime.UtcNow)));

        // Setup default cancel response
        BalanceServiceMock.Setup(x => x.CancelOrderAsync(It.IsAny<string>()))
            .ReturnsAsync((string orderId) =>
                new CancelOrderResult(true, "Order cancelled.", orderId, "cancelled",
                    new BalanceInfo("user-1", 5000, 5000, 0, "USD", DateTime.UtcNow)));
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            // Remove all registrations of IBalanceManagementService
            var descriptorsToRemove = services
                .Where(d =>
                    d.ServiceType == typeof(IBalanceManagementService) ||
                    d.ImplementationType?.Name.Contains("BalanceManagement") == true ||
                    d.ImplementationType?.Name.Contains("CachedBalance") == true)
                .ToList();

            foreach (var d in descriptorsToRemove)
                services.Remove(d);

            // Also remove HttpClient registrations for the service
            var httpClientDescriptors = services
                .Where(d => d.ServiceType.Name.Contains("HttpMessageHandler") &&
                            d.ImplementationType?.FullName?.Contains("BalanceManagement") == true)
                .ToList();
            foreach (var d in httpClientDescriptors)
                services.Remove(d);

            // Register mock as the implementation
            services.AddScoped<IBalanceManagementService>(_ => BalanceServiceMock.Object);
        });
    }
}
