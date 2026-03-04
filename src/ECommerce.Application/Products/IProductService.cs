using ECommerce.Application.DTOs.Responses;

namespace ECommerce.Application.Products;

public interface IProductService
{
    Task<IEnumerable<ProductResponse>> GetProductsAsync();
}
