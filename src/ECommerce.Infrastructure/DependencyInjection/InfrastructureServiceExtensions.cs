using ECommerce.Domain.ExternalServices;
using ECommerce.Domain.Repositories;
using ECommerce.Infrastructure.Caching;
using ECommerce.Infrastructure.Configuration;
using ECommerce.Infrastructure.ExternalServices;
using ECommerce.Infrastructure.HealthChecks;
using ECommerce.Infrastructure.Http;
using ECommerce.Infrastructure.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Polly;
using Polly.Extensions.Http;

namespace ECommerce.Infrastructure.DependencyInjection;

public static class InfrastructureServiceExtensions
{
    public static IServiceCollection AddInfrastructureServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        // Configuration
        var balanceSettings = configuration
            .GetSection(BalanceManagementSettings.SectionName)
            .Get<BalanceManagementSettings>() ?? new BalanceManagementSettings();

        services.Configure<BalanceManagementSettings>(
            configuration.GetSection(BalanceManagementSettings.SectionName));

        // Repository
        services.AddSingleton<IOrderRepository, InMemoryOrderRepository>();

        // Memory Cache
        services.AddMemoryCache();

        // Correlation ID handler
        services.AddTransient<CorrelationIdDelegatingHandler>();

        // HTTP Client with Polly resilience policies
        services.AddHttpClient<BalanceManagementService>(client =>
        {
            client.BaseAddress = new Uri(balanceSettings.BaseUrl);
            client.Timeout = TimeSpan.FromSeconds(balanceSettings.TimeoutSeconds);
            client.DefaultRequestHeaders.Add("Accept", "application/json");
        })
        .AddHttpMessageHandler<CorrelationIdDelegatingHandler>()
        .AddPolicyHandler((serviceProvider, _) => GetRetryPolicy(balanceSettings, serviceProvider))
        .AddPolicyHandler(GetCircuitBreakerPolicy(balanceSettings));

        // Register cached decorator as the interface
        services.AddScoped<IBalanceManagementService>(sp =>
        {
            var inner = sp.GetRequiredService<BalanceManagementService>();
            var cache = sp.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>();
            var logger = sp.GetRequiredService<ILogger<CachedBalanceManagementService>>();
            return new CachedBalanceManagementService(inner, cache, logger);
        });

        // Health check HTTP client (simple, no Polly)
        services.AddHttpClient("HealthCheck", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(5);
        });

        // Health checks
        services.AddHealthChecks()
            .AddCheck<BalanceManagementHealthCheck>(
                "balance-management-api",
                tags: new[] { "external", "api" });

        return services;
    }

    private static IAsyncPolicy<HttpResponseMessage> GetRetryPolicy(
        BalanceManagementSettings settings,
        IServiceProvider serviceProvider)
    {
        var logger = serviceProvider.GetRequiredService<ILogger<BalanceManagementService>>();

        return HttpPolicyExtensions
            .HandleTransientHttpError()
            .Or<TaskCanceledException>()
            .WaitAndRetryAsync(
                retryCount: settings.RetryCount,
                sleepDurationProvider: retryAttempt =>
                {
                    // Exponential backoff with jitter
                    var delay = TimeSpan.FromSeconds(Math.Pow(2, retryAttempt));
                    var jitter = TimeSpan.FromMilliseconds(Random.Shared.Next(0, 500));
                    return delay + jitter;
                },
                onRetry: (outcome, timespan, retryAttempt, _) =>
                {
                    logger.LogWarning(
                        "Retry attempt {RetryAttempt} after {Delay}s. Reason: {Reason}",
                        retryAttempt,
                        timespan.TotalSeconds,
                        outcome.Exception?.Message ?? outcome.Result?.StatusCode.ToString());
                });
    }

    private static IAsyncPolicy<HttpResponseMessage> GetCircuitBreakerPolicy(
        BalanceManagementSettings settings)
    {
        return HttpPolicyExtensions
            .HandleTransientHttpError()
            .CircuitBreakerAsync(
                handledEventsAllowedBeforeBreaking: settings.CircuitBreakerThreshold,
                durationOfBreak: TimeSpan.FromSeconds(settings.CircuitBreakerDurationSeconds),
                onBreak: (outcome, breakDelay) =>
                {
                    Console.WriteLine(
                        $"[Circuit Breaker] OPEN for {breakDelay.TotalSeconds}s. " +
                        $"Reason: {outcome.Exception?.Message ?? outcome.Result?.StatusCode.ToString()}");
                },
                onReset: () => Console.WriteLine("[Circuit Breaker] CLOSED - normal operations resumed."),
                onHalfOpen: () => Console.WriteLine("[Circuit Breaker] HALF-OPEN - testing..."));
    }
}
