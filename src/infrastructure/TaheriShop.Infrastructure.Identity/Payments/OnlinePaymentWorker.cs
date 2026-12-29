using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TaheriShop.Persistence.EF.Identity;

namespace TaheriShop.Infrastructure.Identity.Payments;

public sealed class OnlinePaymentWorker(IServiceScopeFactory scopes, IOptions<OnlinePaymentOptions> settings, ILogger<OnlinePaymentWorker> log, IHostEnvironment environment) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (environment.IsEnvironment("Testing")) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(20));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            if (string.IsNullOrWhiteSpace(settings.Value.AccessToken)) continue;
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<IdentityDataContext>();
                var ids = await db.OnlinePayments.AsNoTracking().Where(p => p.ActiveCustomerId != null && p.Code != null)
                    .OrderBy(p => p.CheckedAtUtc).Select(p => p.Id).Take(20).ToArrayAsync(stoppingToken);
                foreach (var id in ids)
                {
                    using var item = scopes.CreateScope();
                    try { await item.ServiceProvider.GetRequiredService<OnlinePaymentService>().CheckAsync(id, null, null, stoppingToken); }
                    catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning("Online payment {PaymentId} remains unconfirmed; error type {ErrorType}.", id, ex.GetType().Name); }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning("Payment reconciliation could not run; error type {ErrorType}.", ex.GetType().Name); }
        }
    }
}
