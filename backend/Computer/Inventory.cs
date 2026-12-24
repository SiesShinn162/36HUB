using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Hub36.Common;

namespace Hub36.Computer;

public sealed class Db(DbContextOptions<Db> options) : DbContext(options)
{
    public DbSet<Zone> Zones => Set<Zone>();
    public DbSet<Machine> Machines => Set<Machine>();
    public DbSet<Booking> Bookings => Set<Booking>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Machine>().HasIndex(m => m.SessionId).IsUnique().HasFilter("[SessionId] IS NOT NULL");
        model.Entity<Booking>().HasIndex(b => new { b.ComputerId, b.Status, b.End });
        model.Entity<Booking>().HasIndex(b => new { b.MemberId, b.Status, b.End });
    }

    public async Task Seed(bool demo)
    {
        if (await Zones.AnyAsync()) return;
        var now = DateTimeOffset.UtcNow;
        foreach (var (zone, rate, prefix, count, spec) in Demo.Zones)
        {
            Zones.Add(new Zone { Id = zone, Rate = rate });
            if (!demo) continue;
            for (var i = 1; i <= count; i++)
            {
                string id = $"{prefix}-{i:00}";
                var pc = new Machine
                {
                    Id = id, Zone = zone, Spec = spec,
                    Note = id switch { "PC-08" => "Thay bàn phím", "GM-06" => "Kiểm tra tản nhiệt", _ => "" }
                };
                pc.Maintenance = pc.Note.Length > 0;
                var player = Demo.Playing.SingleOrDefault(s => s.ComputerId == id);
                if (player.Id > 0) pc.Assign(player.Id, rate, now.AddMinutes(-player.Minutes));
                Machines.Add(pc);
            }
        }
        if (!demo) return;
        foreach (var (memberId, computerId, startsInMinutes) in Demo.Reserved)
        {
            var start = now.AddMinutes(startsInMinutes);
            Bookings.Add(new Booking { MemberId = memberId, ComputerId = computerId, Start = start, End = start.AddHours(2) });
        }
    }

    public async Task<Machine> MachineById(string? id) =>
        await Machines.FindAsync(Machine.Code(id)) ?? throw new ApiError(404, "Không tìm thấy máy.");

    public async Task<Zone> ZoneById(string? id) =>
        await Zones.FindAsync(id?.Trim()) ?? throw new ApiError(400, "Khu vực không hợp lệ.");

    public IQueryable<Booking> Upcoming(DateTimeOffset now) =>
        Bookings.Where(b => b.Status == "Reserved" && b.End > now);

    public async Task EnsureEditable(Machine pc)
    {
        if (pc.SessionId != null) throw new ApiError(409, "Máy đang có người chơi.");
        if (await Upcoming(DateTimeOffset.UtcNow).AnyAsync(b => b.ComputerId == pc.Id))
            throw new ApiError(409, "Máy có lịch hẹn. Vui lòng xử lý lịch trước.");
    }

    public IQueryable<MachineView> Inventory(DateTimeOffset now,
        DateTimeOffset? start = null, DateTimeOffset? end = null, string? id = null)
    {
        var reserved = Upcoming(now);
        var machines = Machines.AsQueryable();
        if (id != null) machines = machines.Where(m => m.Id == id);
        if (start != null && end != null)
        {
            machines = machines.Where(m => !m.Maintenance && m.SessionId == null &&
                !reserved.Any(b => b.ComputerId == m.Id && b.Start < end && b.End > start));
        }
        return from m in machines
               join z in Zones on m.Zone equals z.Id
               orderby z.Id == "Standard" ? 0 : z.Id == "VIP" ? 1 : 2, m.Id
               select new MachineView(m.Id, z.Id, z.Rate, m.Spec,
                   m.Maintenance ? "Maintenance" : m.SessionId != null ? "Playing" :
                   reserved.Any(b => b.ComputerId == m.Id) ? "Reserved" : "Available", m.Note);
    }
}

public sealed class Zone
{
    [MaxLength(20)] public required string Id { get; init; }
    public int Rate { get; set; }
}

public sealed class Machine
{
    [MaxLength(20)] public required string Id { get; init; }
    [MaxLength(20)] public required string Zone { get; set; }
    [MaxLength(240)] public required string Spec { get; set; }
    public bool Maintenance { get; set; }
    [MaxLength(240)] public string Note { get; set; } = "";
    public int? SessionId { get; private set; }
    public DateTimeOffset? OccupiedAt { get; private set; }
    public int? OccupiedRate { get; private set; }

    public void Assign(int sessionId, int rate, DateTimeOffset now) =>
        (SessionId, OccupiedRate, OccupiedAt) = (sessionId, rate, now);

    public void Release() => (SessionId, OccupiedRate, OccupiedAt) = (null, null, null);

    public static string Code(string? id)
    {
        var code = id?.Trim().ToUpperInvariant() ?? "";
        if (!Regex.IsMatch(code, @"\A[A-Z0-9_-]{1,20}\z"))
            throw new ApiError(400, "Mã máy gồm 1–20 chữ cái, chữ số, dấu gạch ngang hoặc gạch dưới.");
        return code;
    }
}

// Store booking history even if a retired machine is later deleted.
public sealed class Booking
{
    public int Id { get; set; }
    [MaxLength(20)] public required string ComputerId { get; init; }
    public int MemberId { get; init; }
    public DateTimeOffset Start { get; init; }
    public DateTimeOffset End { get; init; }
    [MaxLength(20)] public string Status { get; set; } = "Reserved";
}

public record MachineView(string Id, string Zone, int Rate, string Spec, string Status, string Note);
public record MachineInput(string? Id, string? Zone, string? Spec)
{
    public string Specification() => Spec?.Trim() is { Length: > 0 and <= 240 } value
        ? value : throw new ApiError(400, "Nhập cấu hình máy (tối đa 240 ký tự).");
}
public record RateInput(int Rate);
public record MaintenanceInput(string? Status, string? Note);
public record BookingInput(string? ComputerId, int MemberId, DateTimeOffset Start, DateTimeOffset End);
public record Member(string Role);
