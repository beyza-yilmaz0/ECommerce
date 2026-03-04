using System.Net;
using System.Text.Json;
using ECommerce.Application.DTOs.Responses;
using ECommerce.Domain.Exceptions;
using Polly.CircuitBreaker;

namespace ECommerce.API.Middleware;

public class GlobalExceptionHandlerMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionHandlerMiddleware> _logger;

    public GlobalExceptionHandlerMiddleware(RequestDelegate next, ILogger<GlobalExceptionHandlerMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        
        catch (Exception ex)
        {
            await HandleExceptionAsync(context, ex);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        var correlationId = context.Items["CorrelationId"]?.ToString() ?? "N/A";

        var (statusCode, message) = exception switch
        {
            DomainException domainEx => (domainEx.StatusCode, domainEx.Message),
            BrokenCircuitException => ((int)HttpStatusCode.ServiceUnavailable,
                "The Balance Management service is temporarily unavailable. Please try again later."),
            HttpRequestException httpEx => ((int)HttpStatusCode.BadGateway,
                $"External service unavailable: {httpEx.Message}"),
            TaskCanceledException => ((int)HttpStatusCode.GatewayTimeout,
                "Request to external service timed out. Please try again."),
            OperationCanceledException => ((int)HttpStatusCode.GatewayTimeout,
                "The operation was cancelled."),
            _ => ((int)HttpStatusCode.InternalServerError,
                "An unexpected error occurred. Please try again later.")
        };

        _logger.LogError(exception,
            "Exception occurred. CorrelationId: {CorrelationId}, Type: {ExceptionType}, StatusCode: {StatusCode}, Message: {Message}",
            correlationId, exception.GetType().Name, statusCode, exception.Message);

        context.Response.ContentType = "application/json";
        context.Response.StatusCode = statusCode;

        var response = ApiResponse<object>.ErrorResponse(message);
        var json = JsonSerializer.Serialize(response, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        await context.Response.WriteAsync(json);
    }
}

public static class GlobalExceptionHandlerMiddlewareExtensions
{
    public static IApplicationBuilder UseGlobalExceptionHandler(this IApplicationBuilder app)
    {
        return app.UseMiddleware<GlobalExceptionHandlerMiddleware>();
    }
}
