using Microsoft.EntityFrameworkCore;
using Hub36.Common;

namespace Hub36.Session;

public record Start(string? ComputerId, int MemberId, string? Plan);
public record Transfer(int SessionId, string? ComputerId, int? ExpectedSegmentCount = null);
public record Stop(int SessionId, int? SimulateMinutes, int? ExpectedSegmentCount = null);
public record Checkout(int MemberId, int SessionId);
public record Member(string Role, int Discount);
public record Wallet(int Balance);
public record Quote(string Id, int Rate, DateTimeOffset? NextStart);
public record Occupancy(string Id, int Rate, DateTimeOffset StartedAt);

// All mutations (and recovery) share this gate on the single demo instance.
public sealed class SessionGate
{
    private readonly SemaphoreSlim gate = new(1, 1);

    public async Task<T> Run<T>(Func<Task<T>> work, CancellationToken token)
    {
        await gate.WaitAsync(token);
        try { return await work(); }
        finally { gate.Release(); }
    }
}

public sealed class SessionManager(Db db, PeerClient peers, IConfiguration config)
{
    private async Task<Game> Load(int id) =>
        await db.Games.Include(g => g.Segments).SingleOrDefaultAsync(g => g.Id == id)
            ?? throw new ApiError(404, "Không tìm thấy phiên chơi.");

    public async Task<GameView> Open(Start input)
    {
        if (input.Plan is not ("Hourly" or "Night")) throw new ApiError(400, "Gói giờ chơi không hợp lệ.");
        if (await db.Games.AnyAsync(g => g.MemberId == input.MemberId && g.EndedAt == null))
            throw new ApiError(409, "Khách đã có phiên chơi.");
        var member = await peers.Get<Member>("Identity", $"/internal/members/{input.MemberId}");
        if (member.Role != "Customer") throw new ApiError(400, "Chỉ được mở phiên cho tài khoản khách.");
        var game = new Game
        {
            Id = 1 + (await db.Games.MaxAsync(g => (int?)g.Id) ?? 0),
            Plan = input.Plan, MemberId = input.MemberId, Discount = member.Discount
        };
        db.Games.Add(game);
        return await RequestMachine(game, input.ComputerId);
    }

    public async Task<GameView> Move(Transfer input)
    {
        var game = await Load(input.SessionId);
        game.CheckActive();
        game.CheckLocation(input.ExpectedSegmentCount);
        return await RequestMachine(game, input.ComputerId);
    }

    private async Task<GameView> RequestMachine(Game game, string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length > 20)
            throw new ApiError(400, "Mã máy không hợp lệ.");
        var quote = await peers.Get<Quote>("Computer", "/internal/computers/" + Uri.EscapeDataString(id.Trim()));
        if (game.Current?.ComputerId == quote.Id) throw new ApiError(409, "Khách đang chơi trên máy này.");
        var wallet = await peers.Get<Wallet>("Billing", $"/internal/wallets/{game.MemberId}");
        if (wallet.Balance < game.CostWithNextMinute(quote.Id, quote.Rate, DateTimeOffset.UtcNow))
            throw new ApiError(409, "Số dư không đủ cho một phút chơi. Vui lòng nạp thêm tiền.");
        game.TargetId = quote.Id;
        game.TargetRate = quote.Rate;
        await db.SaveChangesAsync();
        return await Claim(game);
    }

    private async Task<GameView> Claim(Game game)
    {
        var previous = game.Current;
        Occupancy seat;
        try
        {
            seat = await peers.Post<Occupancy>("Computer", "/internal/computers/claim", new
            {
                sessionId = game.Id, game.MemberId, computerId = game.TargetId,
                previousId = previous?.ComputerId, expectedRate = game.TargetRate
            });
        }
        catch (ApiError e) when (e.Status is 400 or 404 or 409)
        {
            if (previous == null) db.Games.Remove(game);
            else game.TargetId = null;
            await db.SaveChangesAsync();
            throw;
        }
        if (previous != null) previous.EndedAt = seat.StartedAt;
        game.Segments.Add(new Segment { ComputerId = seat.Id, Rate = seat.Rate, StartedAt = seat.StartedAt });
        game.TargetId = null;
        await db.SaveChangesAsync();
        return game.View(DateTimeOffset.UtcNow);
    }

    public async Task<GameView> Close(Stop input, int? expectedMember = null)
    {
        if (input.SimulateMinutes != null && !config.GetValue<bool>("Demo"))
            throw new ApiError(403, "Mô phỏng chỉ dùng trong bản demo.");
        var game = await Load(input.SessionId);
        game.CheckLocation(input.ExpectedSegmentCount);
        if (expectedMember != null)
        {
            if (game.MemberId != expectedMember)
                throw new ApiError(409, "Phiên chơi không thuộc thành viên này.");
            if (game.EndedAt != null) return game.View(game.EndedAt.Value);
        }
        if (game.PaymentTime != null) return await Settle(game);
        var now = DateTimeOffset.UtcNow;
        if (input.SimulateMinutes is int minutes) game.ExtraTicks = game.SimulationTicks(now, minutes);
        else game.CheckActive();
        game.PaymentTime = now;
        await db.SaveChangesAsync();
        return await Settle(game);
    }

    private async Task<GameView> Settle(Game game)
    {
        var cutoff = game.PaymentTime!.Value;
        // PaymentTime blocks new orders. Wait for already admitted charges before
        // settlement. An unavailable peer leaves the cutoff intact for recovery.
        if (await peers.Post<bool>("Food", $"/internal/orders/{game.Id}/pending", new { }))
            throw new ApiError(503, "Đang đối soát tiền gọi món. Hệ thống sẽ tự thử lại.");
        var bill = game.View(cutoff);
        try
        {
            await peers.Post<Wallet>("Billing", "/internal/payments", new
            {
                game.MemberId, amount = bill.Cost, type = "Gaming", reference = $"gaming:{game.Id}",
                description = $"Giờ chơi {bill.ComputerId} · {bill.Minutes} phút"
            });
        }
        catch (ApiError e) when (e.Status == 409)
        {
            // A declined payment leaves the seat and running session intact.
            game.PaymentTime = null;
            game.ExtraTicks = 0;
            await db.SaveChangesAsync();
            throw;
        }
        await peers.Post<object>("Computer", "/internal/computers/release",
            new { sessionId = game.Id, bill.ComputerId });
        foreach (var segment in game.Segments)
        {
            segment.StartedAt = segment.StartedAt.AddTicks(-game.ExtraTicks);
            segment.EndedAt = segment.EndedAt?.AddTicks(-game.ExtraTicks) ?? cutoff;
        }
        game.ExtraTicks = 0;
        game.PaymentTime = null;
        game.EndedAt = cutoff;
        await db.SaveChangesAsync();
        return game.View(cutoff);
    }

    public async Task<bool> Recover(int id)
    {
        var game = await Load(id);
        if (game.TargetId != null) await Claim(game);
        else if (game.PaymentTime != null) await Settle(game);
        return true;
    }
}

// Resolve timeouts or restarts without a second charge. Computer transitions
// and Billing payments are idempotent for the recorded session.
public sealed class Recovery(IServiceScopeFactory scopes, SessionGate gate, ILogger<Recovery> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scan = scopes.CreateAsyncScope();
                var db = scan.ServiceProvider.GetRequiredService<Db>();
                var ids = await db.Games.Where(g => g.TargetId != null || g.PaymentTime != null)
                    .Select(g => g.Id).ToArrayAsync(stoppingToken);
                foreach (var id in ids)
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var manager = scope.ServiceProvider.GetRequiredService<SessionManager>();
                    try { await gate.Run(() => manager.Recover(id), stoppingToken); }
                    catch (ApiError ex) { log.LogWarning("Phiên {Id}: {Message}", id, ex.Message); }
                }
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                log.LogError(ex, "Không thể khôi phục các phiên chơi dở dang.");
            }
        }
    }
}
