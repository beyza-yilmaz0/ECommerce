namespace ECommerce.Domain.Exceptions;

public class OrderNotFoundException : DomainException
{
    public OrderNotFoundException(string orderId)
        : base($"Order with ID '{orderId}' was not found.", 404) { }
}

public class InvalidOrderStateException : DomainException
{
    public InvalidOrderStateException(string orderId, string currentState, string expectedState)
        : base($"Order '{orderId}' is in '{currentState}' state. Expected '{expectedState}'.") { }
}

public class InsufficientBalanceException : DomainException
{
    public InsufficientBalanceException(string message)
        : base(message) { }

    public InsufficientBalanceException(decimal required, decimal available)
        : base($"Insufficient balance. Required: {required:C}, Available: {available:C}.") { }
}

public class ProductNotFoundException : DomainException
{
    public ProductNotFoundException(string productId)
        : base($"Product with ID '{productId}' was not found.", 404) { }
}

public class InsufficientStockException : DomainException
{
    public InsufficientStockException(string productId, int requested, int available)
        : base($"Insufficient stock for product '{productId}'. Requested: {requested}, Available: {available}.") { }
}

public class ExternalServiceException : DomainException
{
    public ExternalServiceException(string serviceName, string message)
        : base($"External service '{serviceName}' error: {message}", 502) { }
}

public class DuplicateProductException : DomainException
{
    public DuplicateProductException(string productId)
        : base($"Duplicate product ID '{productId}' in order request. Combine quantities instead.") { }
}
