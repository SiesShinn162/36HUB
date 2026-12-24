using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Hub36.Common;

namespace Hub36.Session;

public sealed class Db(DbContextOptions<Db> options) : DbContext(options)
{
    public DbSet<Game> Games => Set<Game>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Game>().HasIndex(g => g.MemberId).IsUnique().HasFilter("[EndedAt] IS NULL");
        model.Entity<Game>().HasMany(g => g.Segments).WithOne().HasForeignKey("GameId");
    }

    public async Task Seed(bool demo)
    {
        if (!demo || await Games.AnyAsync()) return;
        var now = DateTimeOffset.UtcNow;
        foreach (var (id, member, pc, minutes) in Demo.Playing)
        {
            var zone = Demo.Zones.Single(z => pc.StartsWith(z.Prefix + "-", StringComparison.Ordinal));
            Games.Add(new Game
            {
                Id = id, MemberId = member, Plan = "Hourly", Discount = member % 4 * 5,
                Segments = [new Segment { ComputerId = pc, Rate = zone.Rate, StartedAt = now.AddMinutes(-minutes) }]
            });
        }
    }
}

public sealed class Game
{
    [DatabaseGenerated(DatabaseGeneratedOption.None)] public int Id { get; init; }
    public int MemberId { get; init; }
    [MaxLength(12)] public required string Plan { get; init; }
    public int Discount { get; init; }
    public DateTimeOffset? EndedAt { get; set; }
    public List<Segment> Segments { get; init; } = [];

    // Record an in-flight operation before calling a peer. Recovery uses the
    // same seat, quote and cutoff even if the process stops between calls.
    [MaxLength(20)] public string? TargetId { get; set; }
    public int TargetRate { get; set; }
    public DateTimeOffset? PaymentTime { get; set; }
    public long ExtraTicks { get; set; }
    [NotMapped] public bool Pending => TargetId != null || PaymentTime != null;
    [NotMapped] public Segment? Current => Segments.SingleOrDefault(s => s.EndedAt == null);

    public void CheckActive()
    {
        if (EndedAt != null) throw new ApiError(409, "Phiên chơi đã kết thúc.");
        if (Pending) throw new ApiError(409, "Đang xử lý phiên chơi. Vui lòng thử lại sau.");
    }

    // Each successful transfer appends a segment, even if the player returns to the first PC.
    public void CheckLocation(int? expectedSegmentCount)
    {
        if (expectedSegmentCount is int count && count != Segments.Count)
            throw new ApiError(409, "Khách đã chuyển máy. Hãy mở lại phiên.");
    }

    // Backdate start and transfers. Only the final segment grows, and
    // neither the preview nor the invoice needs a future timestamp.
    public long SimulationTicks(DateTimeOffset now, int minutes)
    {
        CheckActive();
        var elapsed = now - Segments.Min(s => s.StartedAt);
        if (minutes is < 1 or > 1440 || elapsed.TotalMinutes > minutes)
            throw new ApiError(400, "Chọn 1–1.440 phút và không ít hơn thời gian đã chơi.");
        return TimeSpan.FromMinutes(minutes).Ticks - elapsed.Ticks;
    }

    public int CostWithNextMinute(string computerId, int rate, DateTimeOffset now)
    {
        var rows = Segments.OrderBy(s => s.StartedAt).ThenBy(s => s.Id)
            .Select(s => new SegmentView(s.ComputerId, s.Rate, s.StartedAt, s.EndedAt ?? now))
            .Append(new SegmentView(computerId, rate, now, null))
            .ToArray();
        return Tariff.Cost(rows, now.AddMinutes(1), Plan, Discount);
    }

    public GameView View(DateTimeOffset now, int? simulateMinutes = null)
    {
        long shift = simulateMinutes is int minutesToShow ? SimulationTicks(now, minutesToShow) : ExtraTicks;
        var rows = Segments.OrderBy(s => s.StartedAt).ThenBy(s => s.Id)
            .Select(s => new SegmentView(s.ComputerId, s.Rate,
                s.StartedAt.AddTicks(-shift), s.EndedAt?.AddTicks(-shift))).ToArray();
        var start = rows[0].StartedAt;
        var end = EndedAt ?? PaymentTime ?? now;
        var elapsed = end - start;
        int minutes = Math.Max(1, (int)Math.Ceiling(elapsed.TotalMinutes));
        var billedUntil = elapsed < TimeSpan.FromMinutes(1) ? start.AddMinutes(1) : end;
        var cost = Tariff.Cost(rows, billedUntil, Plan, Discount);
        return new GameView(Id, rows[^1].ComputerId, MemberId, start, EndedAt, minutes, cost, Plan, Discount, rows, Pending);
    }
}

public sealed class Segment
{
    public int Id { get; set; }
    [MaxLength(20)] public required string ComputerId { get; init; }
    public int Rate { get; init; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? EndedAt { get; set; }
}

public record SegmentView(string ComputerId, int Rate, DateTimeOffset StartedAt, DateTimeOffset? EndedAt, int Cost = 0);
public record GameView(int Id, string ComputerId, int MemberId, DateTimeOffset StartedAt, DateTimeOffset? EndedAt,
    int Minutes, int Cost, string Plan, int Discount, SegmentView[] Segments, bool Pending);

public static class Tariff
{
    // 22:00–06:00 Vietnam time equals 15:00–23:00 UTC. The difference
    // between two cumulative totals handles midnight and multiple nights.
    private static long NightTicksUntil(DateTimeOffset time)
    {
        long days = time.UtcTicks / TimeSpan.TicksPerDay;
        long withinDay = time.UtcTicks % TimeSpan.TicksPerDay;
        const long length = 8 * TimeSpan.TicksPerHour;
        return days * length + Math.Clamp(withinDay - 15 * TimeSpan.TicksPerHour, 0, length);
    }

    public static int Cost(SegmentView[] segments, DateTimeOffset billedUntil, string plan, int discount)
    {
        decimal gross = 0;
        int total = 0;
        for (int i = 0; i < segments.Length; i++)
        {
            var s = segments[i];
            var end = s.EndedAt ?? billedUntil;
            // The one-minute minimum applies once, across all computers.
            if (i == segments.Length - 1 && end < billedUntil) end = billedUntil;
            decimal ticks = (end - s.StartedAt).Ticks;
            if (plan == "Night") ticks -= 0.3m * (NightTicksUntil(end) - NightTicksUntil(s.StartedAt));
            gross += ticks * s.Rate / TimeSpan.TicksPerHour;
            // Differences of rounded cumulative charges keep all lines equal to the receipt.
            decimal accrued = Math.Round(gross * (100 - discount) / 100, MidpointRounding.AwayFromZero);
            if (accrued > int.MaxValue) throw new ApiError(409, "Phí phiên vượt giới hạn giao dịch.");
            segments[i] = s with { Cost = (int)accrued - total };
            total = (int)accrued;
        }
        return total;
    }
}
