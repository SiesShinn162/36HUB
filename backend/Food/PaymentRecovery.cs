using Microsoft.EntityFrameworkCore;

namespace Hub36.Food;

// One Food process serializes stock edits, status changes and payment recovery.
public sealed class FoodWrites : IEndpointFilter
{
    public static readonly SemaphoreSlim Gate = new(1, 1);

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (HttpMethods.IsGet(context.HttpContext.Request.Method)) return await next(context);
        await Gate.WaitAsync(context.HttpContext.RequestAborted);
        try { return await next(context); }
        finally { Gate.Release(); }
    }
}

public sealed class PaymentRecovery(IServiceScopeFactory scopes, ILogger<PaymentRecovery> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<FoodDb>();
                var ids = await db.Orders.Where(o => o.Action != null).OrderBy(o => o.Id)
                    .Select(o => o.Id).ToArrayAsync(stoppingToken);
                foreach (int id in ids) await Retry(id, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Không thể kiểm tra giao dịch đơn món đang chờ.");
            }
        }
    }

    private async Task Retry(int id, CancellationToken stoppingToken)
    {
        await FoodWrites.Gate.WaitAsync(stoppingToken);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<FoodDb>();
            var pending = await db.Orders.Include(o => o.Items)
                .SingleOrDefaultAsync(o => o.Id == id && o.Action != null, stoppingToken);
            if (pending is not null)
                await scope.ServiceProvider.GetRequiredService<Orders>().Settle(pending);
        }
        catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Chưa xử lý xong giao dịch của đơn #{OrderId}.", id);
        }
        finally { FoodWrites.Gate.Release(); }
    }
}
