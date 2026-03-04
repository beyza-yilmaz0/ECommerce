using ECommerce.Application.DTOs.Responses;
using ECommerce.Application.Mappings;
using ECommerce.Domain.ExternalServices;
using Microsoft.Extensions.Logging;

namespace ECommerce.Application.Products;

public class ProductService : IProductService
{
    private readonly IBalanceManagementService _balanceManagementService;
    private readonly ILogger<ProductService> _logger;

    public ProductService(
        IBalanceManagementService balanceManagementService,
        ILogger<ProductService> logger)
    {
        _balanceManagementService = balanceManagementService;
        _logger = logger;
    }

    public async Task<IEnumerable<ProductResponse>> GetProductsAsync()
    {
        _logger.LogInformation("Fetching products from Balance Management service");

        var products = await _balanceManagementService.GetProductsAsync();

        var productList = products.ToList();
        _logger.LogInformation("Retrieved {ProductCount} products", productList.Count);

        return productList.Select(p => p.ToResponse());
    }
}
