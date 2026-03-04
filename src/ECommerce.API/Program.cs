using System.Reflection;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using ECommerce.API.Middleware;
using ECommerce.Application.Orders;
using ECommerce.Application.Products;
using ECommerce.Application.Validators;
using ECommerce.Infrastructure.DependencyInjection;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.OpenApi.Models;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

// --- Infrastructure Services (Repository, HttpClient, Caching, Health Checks) ---
builder.Services.AddInfrastructureServices(builder.Configuration);

// --- OpenTelemetry (Tracing, Metrics, Logging) ---
var otlpEndpoint = builder.Configuration["OpenTelemetry:OtlpEndpoint"];

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService("ECommerce.API"))
    .WithTracing(tracing =>
    {
        tracing
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation();

        if (!string.IsNullOrEmpty(otlpEndpoint))
            tracing.AddOtlpExporter(opts => opts.Endpoint = new Uri(otlpEndpoint));
        else
            tracing.AddConsoleExporter();
    })
    .WithMetrics(metrics =>
    {
        metrics
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation();

        if (!string.IsNullOrEmpty(otlpEndpoint))
            metrics.AddOtlpExporter(opts => opts.Endpoint = new Uri(otlpEndpoint));
        else
            metrics.AddConsoleExporter();
    });

builder.Logging.AddOpenTelemetry(logging =>
{
    logging.IncludeScopes = true;
    logging.IncludeFormattedMessage = true;

    if (!string.IsNullOrEmpty(otlpEndpoint))
        logging.AddOtlpExporter(o => o.Endpoint = new Uri(otlpEndpoint));
    else
        logging.AddConsoleExporter();
});

// --- Application Services ---
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IOrderService, OrderService>();

// Validators
builder.Services.AddValidatorsFromAssemblyContaining<CreateOrderRequestValidator>();

// --- API Services ---

// Controllers
builder.Services.AddControllers();

// Rate Limiting
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddFixedWindowLimiter("fixed", limiterOptions =>
    {
        limiterOptions.PermitLimit = 100;
        limiterOptions.Window = TimeSpan.FromMinutes(1);
        limiterOptions.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        limiterOptions.QueueLimit = 10;
    });

    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.ContentType = "application/json";
        var response = new
        {
            success = false,
            message = "Too many requests. Please try again later.",
            errors = (List<string>?)null
        };
        await context.HttpContext.Response.WriteAsJsonAsync(response, cancellationToken);
    };
});

// Response Compression
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
});

// Swagger/OpenAPI
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "E-Commerce Payment Integration API",
        Version = "v1",
        Description = "E-Commerce backend API integrating with Balance Management service for payment processing. "
            + "This API provides endpoints for product listing, order creation with fund reservation, "
            + "and order completion/cancellation with finalized payments.",
        Contact = new OpenApiContact
        {
            Name = "API Support",
            Email = "support@ecommerce.com"
        },
        License = new OpenApiLicense
        {
            Name = "MIT",
        }
    });

    var xmlFilename = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFilename);
    if (File.Exists(xmlPath))
        options.IncludeXmlComments(xmlPath);
});

// CORS
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader()
              .WithExposedHeaders("X-Correlation-Id");
    });
});

var app = builder.Build();

// --- Middleware Pipeline (order matters!) ---

// 1. Security headers first
app.UseSecurityHeaders();

// 2. Correlation ID tracking
app.UseCorrelationId();

// 3. Request logging (with timing)
app.UseRequestLogging();

// 4. Global exception handler
app.UseGlobalExceptionHandler();

// 5. Response compression
app.UseResponseCompression();

// 6. Swagger
app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "E-Commerce API v1");
    options.RoutePrefix = string.Empty;
});

// 7. CORS
app.UseCors();

// 8. Rate limiting
app.UseRateLimiter();

// 9. Controllers
app.MapControllers().RequireRateLimiting("fixed");

// 10. Health checks
app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = WriteHealthCheckResponse
});

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("external"),
    ResponseWriter = WriteHealthCheckResponse
});

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false // Just checks if the app is running
});

app.Run();

static async Task WriteHealthCheckResponse(HttpContext context, HealthReport report)
{
    context.Response.ContentType = "application/json";

    var response = new
    {
        status = report.Status.ToString(),
        totalDuration = report.TotalDuration.TotalMilliseconds,
        checks = report.Entries.Select(entry => new
        {
            name = entry.Key,
            status = entry.Value.Status.ToString(),
            description = entry.Value.Description,
            duration = entry.Value.Duration.TotalMilliseconds,
            exception = entry.Value.Exception?.Message
        })
    };

    await context.Response.WriteAsJsonAsync(response, new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    });
}

// Make Program class accessible for integration tests
public partial class Program { }
