using ECommerce.Application.DTOs.Requests;
using ECommerce.Application.DTOs.Responses;
using ECommerce.Application.Mappings;
using ECommerce.Domain.Entities;
using ECommerce.Domain.Enums;
using ECommerce.Domain.Exceptions;
using ECommerce.Domain.ExternalServices;
using ECommerce.Domain.Repositories;
using Microsoft.Extensions.Logging;

namespace ECommerce.Application.Orders;

public class OrderService : IOrderService
{
    private readonly IOrderRepository _orderRepository;
    private readonly IBalanceManagementService _balanceManagementService;
    private readonly ILogger<OrderService> _logger;

    public OrderService(
        IOrderRepository orderRepository,
        IBalanceManagementService balanceManagementService,
        ILogger<OrderService> logger)
    {
        _orderRepository = orderRepository;
        _balanceManagementService = balanceManagementService;
        _logger = logger;
    }

    public async Task<(OrderResponse Order, bool IsExisting)> CreateOrderAsync(CreateOrderRequest request)
    {
        // Idempotency check
        if (!string.IsNullOrEmpty(request.IdempotencyKey))
        {
            var existingOrder = await _orderRepository.GetByIdempotencyKeyAsync(request.IdempotencyKey);
            if (existingOrder is not null)
            {
                _logger.LogInformation("Returning existing order {OrderId} for idempotency key {Key}",
                    existingOrder.Id, request.IdempotencyKey);
                return (existingOrder.ToResponse(), true);
            }
        }

        _logger.LogInformation("Creating new order with {ItemCount} items", request.Items.Count);

        // Fetch products to validate and get pricing
        var products = (await _balanceManagementService.GetProductsAsync()).ToList();

        //Build order items with validation
        var orderItems = new List<OrderItem>();
        foreach (var item in request.Items)
        {
            var product = products.FirstOrDefault(p => p.Id == item.ProductId)
                ?? throw new ProductNotFoundException(item.ProductId);

            if (!product.IsInStock(item.Quantity))
                throw new InsufficientStockException(product.Id, item.Quantity, product.Stock);

            orderItems.Add(new OrderItem
            {
                ProductId = product.Id,
                ProductName = product.Name,
                Quantity = item.Quantity,
                UnitPrice = product.Price
            });
        }

        //Create order entity
        var order = new Order
        {
            Id = Guid.NewGuid().ToString(),
            Items = orderItems,
            IdempotencyKey = request.IdempotencyKey
        };

        //Reserve funds via Balance Management API (preorder)
        try
        {
            var preOrderResult = await _balanceManagementService.CreatePreOrderAsync(
                order.Id, order.TotalAmount, request.IdempotencyKey);

            if (!preOrderResult.Success)
            {
                order.MarkAsFailed(preOrderResult.Message);
                await _orderRepository.AddAsync(order);

                _logger.LogWarning("Fund reservation failed for order {OrderId}: {Message}",
                    order.Id, preOrderResult.Message);

                throw new InsufficientBalanceException(preOrderResult.Message);
            }

            order.MarkAsReserved();
            _logger.LogInformation("Funds reserved for order {OrderId}. Amount: {Amount}",
                order.Id, order.TotalAmount);
        }
        catch (Exception ex) when (ex is not DomainException)
        {
            _logger.LogError(ex, "Failed to reserve funds for order {OrderId}", order.Id);

            order.MarkAsFailed($"Payment service error: {ex.Message}");
            await _orderRepository.AddAsync(order);

            throw new ExternalServiceException("BalanceManagement", ex.Message);
        }

        // Persist order
        await _orderRepository.AddAsync(order);

        _logger.LogInformation("Order {OrderId} created successfully with status {Status}",
            order.Id, order.Status);

        return (order.ToResponse(), false);
    }

    public async Task<OrderResponse> CompleteOrderAsync(string orderId)
    {
        return await TransitionOrderAsync(
            orderId,
            OrderStatus.Completed,
            async id => { var r = await _balanceManagementService.CompleteOrderAsync(id); return (r.Success, r.Message); },
            order => order.MarkAsCompleted());
    }

    public async Task<OrderResponse> CancelOrderAsync(string orderId)
    {
        return await TransitionOrderAsync(
            orderId,
            OrderStatus.Cancelled,
            async id => { var r = await _balanceManagementService.CancelOrderAsync(id); return (r.Success, r.Message); },
            order => order.MarkAsCancelled());
    }

    private async Task<OrderResponse> TransitionOrderAsync(
        string orderId,
        OrderStatus targetStatus,
        Func<string, Task<(bool Success, string Message)>> serviceAction,
        Action<Order> markAction)
    {
        _logger.LogInformation("Transitioning order {OrderId} to {Status}", orderId, targetStatus);

        var order = await _orderRepository.GetByIdAsync(orderId)
            ?? throw new OrderNotFoundException(orderId);

        if (order.Status == targetStatus)
        {
            _logger.LogInformation("Order {OrderId} is already {Status}, returning idempotent response",
                orderId, targetStatus);
            return order.ToResponse();
        }

        if (order.Status != OrderStatus.Reserved)
            throw new InvalidOrderStateException(orderId, order.Status.ToString(), OrderStatus.Reserved.ToString());

        try
        {
            var result = await serviceAction(orderId);

            if (!result.Success)
            {
                _logger.LogWarning("Failed to transition order {OrderId} to {Status}: {Message}",
                    orderId, targetStatus, result.Message);
                throw new ExternalServiceException("BalanceManagement", result.Message);
            }

            markAction(order);
            await _orderRepository.UpdateAsync(order);

            _logger.LogInformation("Order {OrderId} transitioned to {Status} successfully", orderId, targetStatus);
        }
        catch (Exception ex) when (ex is not DomainException)
        {
            _logger.LogError(ex, "Failed to transition order {OrderId} to {Status}", orderId, targetStatus);
            throw new ExternalServiceException("BalanceManagement", ex.Message);
        }

        return order.ToResponse();
    }

    public async Task<OrderResponse?> GetOrderAsync(string orderId)
    {
        var order = await _orderRepository.GetByIdAsync(orderId);
        return order?.ToResponse();
    }

    public async Task<IEnumerable<OrderResponse>> GetAllOrdersAsync()
    {
        var orders = await _orderRepository.GetAllAsync();
        return orders.Select(o => o.ToResponse());
    }
}
