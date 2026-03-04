# E-Commerce Payment Integration API

A .NET 8 backend API for e-commerce payment processing, integrated with the Balance Management service for fund reservation, order completion, and cancellation. Built with Clean Architecture, SOLID principles, and advanced resilience patterns.

## Architecture

The solution follows **Clean Architecture** with 4 layers:

```
┌─────────────────────────────────────────────────┐
│                   API Layer                      │
│  Controllers, Middleware, Program.cs             │
├─────────────────────────────────────────────────┤
│              Application Layer                   │
│  Services, DTOs, Validators, Mappings            │
├─────────────────────────────────────────────────┤
│             Infrastructure Layer                 │
│  External Services, Repositories, Caching,       │
│  Health Checks, Polly Resilience                 │
├─────────────────────────────────────────────────┤
│                Domain Layer                      │
│  Entities, Enums, Exceptions, Interfaces         │
└─────────────────────────────────────────────────┘
```

**Dependency Rule**: Each layer only depends on layers below it. The Domain layer has zero external dependencies.

## Project Structure

```
src/
├── ECommerce.Domain/           # Entities, Enums, Exceptions, Interfaces
├── ECommerce.Application/      # Services, DTOs, Validators, Mappings
├── ECommerce.Infrastructure/   # External APIs, Repositories, Caching, Health Checks
└── ECommerce.API/              # Controllers, Middleware, Program.cs

tests/
├── ECommerce.UnitTests/        # Unit tests with mocks (Services, Validators, Domain)
└── ECommerce.IntegrationTests/ # Integration tests with WebApplicationFactory
```

## API Endpoints

| Method | Endpoint                    | Description                          |
|--------|-----------------------------|--------------------------------------|
| GET    | `/api/products`             | List available products with pricing |
| POST   | `/api/orders/create`        | Create order and reserve funds       |
| POST   | `/api/orders/{id}/complete` | Complete order and finalize payment  |
| POST   | `/api/orders/{id}/cancel`   | Cancel order and release funds       |
| GET    | `/api/orders/{id}`          | Get order by ID                      |
| GET    | `/api/orders`               | List all orders                      |
| GET    | `/health`                   | Full health check (with external)    |
| GET    | `/health/ready`             | Readiness check (external services)  |
| GET    | `/health/live`              | Liveness check (app running)         |

## Order Flow

```
              ┌─────────┐
              │ Pending  │
              └────┬─────┘
                   │ CreatePreOrder (reserve funds)
                   ▼
              ┌─────────┐
         ┌────│ Reserved │────┐
         │    └─────────┘    │
         │                   │
    Complete              Cancel
         │                   │
         ▼                   ▼
   ┌───────────┐      ┌───────────┐
   │ Completed  │      │ Cancelled │
   └───────────┘      └───────────┘

   (On failure at any stage → Failed)
```

## Key Features

### Resilience Patterns (Polly)
- **Retry Policy**: Exponential backoff with jitter (3 retries: ~2s, ~4s, ~8s)
- **Circuit Breaker**: Opens after 5 consecutive failures, stays open for 30s
- **Timeout**: 30-second timeout for all external service calls

### Security
- **Rate Limiting**: Fixed-window (100 requests/minute)
- **Security Headers**: X-Content-Type-Options, X-Frame-Options, X-XSS-Protection, Referrer-Policy
- **CORS**: Configurable cross-origin policy with exposed correlation headers
- **Non-root Docker user**: Container runs as unprivileged user

### Performance
- **Product Caching**: In-memory cache with 5-minute TTL (auto-invalidated on order operations)
- **Response Compression**: Enabled for HTTPS responses
- **Thread-safe Repository**: ConcurrentDictionary-based in-memory storage

### Observability
- **Correlation ID**: Auto-generated X-Correlation-Id header on every request/response
- **Structured Logging**: Consistent log format with correlation context
- **Request Logging Middleware**: HTTP method, path, status code, and elapsed time
- **Health Checks**: Liveness, readiness (Balance Management API), and detailed health endpoints

### Validation (FluentValidation)
- Items list cannot be null or empty (max 50 items)
- No duplicate product IDs in a single order
- Product ID is required (max 100 chars)
- Quantity must be between 1 and 100
- Product existence and stock availability validated against external service

### Error Handling
- **Global Exception Handler Middleware**: Catches all unhandled exceptions
- **Domain-Specific Exceptions**: `OrderNotFoundException`, `ProductNotFoundException`, `InsufficientBalanceException`, `InsufficientStockException`, `InvalidOrderStateException`, `DuplicateProductException`, `ExternalServiceException`
- **Circuit Breaker Handling**: Returns 503 Service Unavailable when circuit is open
- **Consistent API Response**: `ApiResponse<T>` envelope for all responses

### Design Patterns
- **Clean Architecture**: 4-layer separation with dependency inversion
- **Repository Pattern**: `IOrderRepository` with thread-safe in-memory implementation
- **Decorator Pattern**: `CachedBalanceManagementService` wrapping `BalanceManagementService`
- **Middleware Pipeline**: Cross-cutting concerns (logging, security, error handling, correlation)
- **Dependency Injection**: All services registered via built-in .NET DI container
- **DTO Pattern**: Separate request/response models from domain entities
- **SOLID Principles**: Single responsibility, open-closed, interface segregation, dependency inversion

## Prerequisites

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- [Docker](https://docs.docker.com/get-docker/) (optional, for containerization)

## Getting Started

### Local Development

```bash
# Restore dependencies
dotnet restore

# Build the solution
dotnet build

# Run the API
dotnet run --project src/ECommerce.API

# The API will be available at http://localhost:5000
# Swagger UI: http://localhost:5000
```

### Docker

```bash
# Build and run with Docker Compose
docker-compose up --build

# The API will be available at http://localhost:8080
```

## Running Tests

```bash
# Run all tests
dotnet test

# Run with coverage report
dotnet test --collect:"XPlat Code Coverage" --results-directory ./TestResults

# Run unit tests only
dotnet test tests/ECommerce.UnitTests

# Run integration tests only
dotnet test tests/ECommerce.IntegrationTests

# Run with verbose output
dotnet test --verbosity normal
```

### Test Coverage

The solution includes comprehensive tests:

- **Unit Tests**: Services (OrderService, ProductService), Validators (CreateOrderRequestValidator), Domain entities (Order, Product, OrderItem)
- **Integration Tests**: Full endpoint testing (Products, Orders CRUD), order lifecycle flows, error scenarios, security headers, health checks
- **Coverage Reporting**: Uses coverlet for code coverage collection (XPlat Code Coverage)

## Configuration

Configuration via `appsettings.json` or environment variables:

| Setting                                    | Default | Description                        |
|--------------------------------------------|---------|------------------------------------|
| `BalanceManagement:BaseUrl`                | (set)   | Balance Management API URL         |
| `BalanceManagement:TimeoutSeconds`         | 30      | HTTP request timeout               |
| `BalanceManagement:RetryCount`             | 3       | Number of retry attempts           |
| `BalanceManagement:CircuitBreakerThreshold`| 5       | Failures before circuit opens      |
| `BalanceManagement:CircuitBreakerDurationSeconds` | 30 | Circuit breaker open duration |

## Tech Stack

- **.NET 8** / ASP.NET Core 8
- **FluentValidation** - Request validation
- **Polly** - Resilience and transient-fault handling
- **Swashbuckle** - Swagger/OpenAPI documentation
- **xUnit** + **Moq** + **FluentAssertions** - Testing
- **coverlet** - Code coverage reporting
- **Docker** - Multi-stage containerization with health checks
