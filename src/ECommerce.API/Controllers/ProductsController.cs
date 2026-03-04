using ECommerce.Application.DTOs.Responses;
using ECommerce.Application.Products;
using Microsoft.AspNetCore.Mvc;

namespace ECommerce.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public class ProductsController : ControllerBase
{
    private readonly IProductService _productService;

    public ProductsController(IProductService productService)
    {
        _productService = productService;
    }

    /// <summary>
    /// Get all available products with pricing information.
    /// </summary>
    /// <returns>List of products from Balance Management service.</returns>
    /// <response code="200">Returns the list of products</response>
    /// <response code="502">Balance Management service is unavailable</response>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<ProductResponse>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status502BadGateway)]
    public async Task<IActionResult> GetProducts()
    {
        var products = await _productService.GetProductsAsync();
        return Ok(ApiResponse<IEnumerable<ProductResponse>>.SuccessResponse(products, "Products retrieved successfully."));
    }
}
