using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using POS.Infrastructure.Persistence;

namespace POS.Infrastructure.Payments;

public sealed class SePayWorker(IServiceScopeFactory scopes, IOptions<SePayOptions> options,
    ILogger<SePayWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var nextRecovery = DateTime.MinValue;
        var failures = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (options.Value.IsConfigured)
                {
                    for (var i = 0; i < 100; i++)
                    {
                        using var scope = scopes.CreateScope();
                        if (!await scope.ServiceProvider.GetRequiredService<SePaySettlementService>().ProcessNextAsync(stoppingToken)) break;
                    }
                    if (options.Value.ReconciliationEnabled && DateTime.UtcNow >= nextRecovery)
                    {
                        using var scope = scopes.CreateScope();
                        await scope.ServiceProvider.GetRequiredService<SePayReconciliationService>().RecoverAsync(stoppingToken);
                        nextRecovery = DateTime.UtcNow.AddSeconds(Math.Clamp(options.Value.ReconciliationIntervalSeconds, 30, 3600));
                    }
                }
                failures = 0;
                await Task.Delay(1000, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                // Do not log exception messages/URLs: provider and DB diagnostics can contain account data.
                logger.LogWarning("SePay processing retry after {ErrorType}", ex.GetType().Name);
                failures = Math.Min(failures + 1, 6);
                await Task.Delay(ex is SePayRateLimitException limited ? limited.RetryAfter : TimeSpan.FromSeconds(Math.Pow(2, failures)), stoppingToken);
            }
        }
    }
}
