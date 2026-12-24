using Microsoft.EntityFrameworkCore;
using Hub36.Common;
using Hub36.Computer;

var builder = WebApplication.CreateBuilder(args);
builder.AddHub36<Db>("Computer");
var app = builder.Build();
app.UseHub36();
await app.InitDb<Db>(db => db.Seed(app.Configuration.GetValue<bool>("Demo")));

// The demo runs one process per service. Serialize all inventory mutations,
// including internal session transitions, between availability check and save.
var gate = new SemaphoreSlim(1, 1);
var routes = app.MapGroup("");
routes.AddEndpointFilter(async (context, next) =>
{
    if (HttpMethods.IsGet(context.HttpContext.Request.Method)) return await next(context);
    await gate.WaitAsync(context.HttpContext.RequestAborted);
    try { return await next(context); }
    finally { gate.Release(); }
});
var api = routes.MapGroup("/api").RequireAuthorization();
var machines = api.MapGroup("/computers");

api.MapGet("/zones", (Db db) => db.Zones.OrderBy(z => z.Rate).ToListAsync());
api.MapPut("/zones/{zone}", async (string zone, RateInput input, Db db) =>
{
    if (input.Rate is < 1000 or > 1000000)
        throw new ApiError(400, "Đơn giá phải từ 1.000 đến 1.000.000 đ/giờ.");
    var current = await db.ZoneById(zone);
    current.Rate = input.Rate;
    await db.SaveChangesAsync();
    return current;
}).RequireAuthorization("Admin");

machines.MapGet("/", (Db db) => db.Inventory(DateTimeOffset.UtcNow).ToListAsync());
machines.MapGet("/available", (DateTimeOffset start, DateTimeOffset end, Db db) =>
{
    var now = DateTimeOffset.UtcNow;
    ValidateTimes(start, end, now);
    return db.Inventory(now, start, end).ToListAsync();
});
machines.MapPost("/", async (MachineInput input, Db db) =>
{
    string id = Machine.Code(input.Id);
    if (await db.Machines.AnyAsync(pc => pc.Id == id))
        throw new ApiError(409, "Mã máy đã tồn tại.");
    var zone = await db.ZoneById(input.Zone);
    db.Machines.Add(new Machine { Id = id, Zone = zone.Id, Spec = input.Specification() });
    await db.SaveChangesAsync();
    return await db.Inventory(DateTimeOffset.UtcNow, id: id).SingleAsync();
}).RequireAuthorization("Admin");
machines.MapPut("/{id}", async (string id, MachineInput input, Db db) =>
{
    var pc = await db.MachineById(id);
    if (input.Id != null && Machine.Code(input.Id) != pc.Id)
        throw new ApiError(400, "Không thể đổi mã máy.");
    await db.EnsureEditable(pc);
    pc.Zone = (await db.ZoneById(input.Zone)).Id;
    pc.Spec = input.Specification();
    await db.SaveChangesAsync();
    return await db.Inventory(DateTimeOffset.UtcNow, id: pc.Id).SingleAsync();
}).RequireAuthorization("Admin");
machines.MapDelete("/{id}", async (string id, Db db) =>
{
    var pc = await db.MachineById(id);
    await db.EnsureEditable(pc);
    db.Machines.Remove(pc);
    await db.SaveChangesAsync();
    return Results.NoContent();
}).RequireAuthorization("Admin");
machines.MapPatch("/{id}/status", async (string id, MaintenanceInput input, Db db) =>
{
    if (input.Status is not ("Maintenance" or "Available") || input.Note?.Length > 240)
        throw new ApiError(400, "Trạng thái không hợp lệ hoặc ghi chú dài hơn 240 ký tự.");
    var pc = await db.MachineById(id);
    await db.EnsureEditable(pc);
    pc.Maintenance = input.Status == "Maintenance";
    pc.Note = pc.Maintenance ? input.Note?.Trim() ?? "" : "";
    await db.SaveChangesAsync();
    return await db.Inventory(DateTimeOffset.UtcNow, id: pc.Id).SingleAsync();
}).RequireAuthorization("Staff");

api.MapGet("/bookings", async (HttpContext http, Db db) =>
{
    var bookings = db.Bookings.AsNoTracking().AsQueryable();
    if (!http.IsStaff()) bookings = bookings.Where(b => b.MemberId == http.UserId());
    var list = await bookings.OrderByDescending(b => b.Start).ToListAsync();
    var now = DateTimeOffset.UtcNow;
    foreach (var b in list)
        if (b.Status == "Reserved" && b.End <= now) b.Status = "Expired";
    return list;
});
api.MapPost("/bookings", async (BookingInput input, HttpContext http, Db db, PeerClient peers) =>
{
    if (!http.IsStaff() && input.MemberId != http.UserId())
        throw new ApiError(403, "Bạn chỉ được đặt máy cho chính mình.");
    var pc = await db.MachineById(input.ComputerId);
    var member = await peers.Get<Member>("Identity", $"/internal/members/{input.MemberId}");
    if (member.Role != "Customer") throw new ApiError(400, "Chỉ được đặt máy cho tài khoản khách.");
    var now = DateTimeOffset.UtcNow;
    ValidateTimes(input.Start, input.End, now);
    if (pc.Maintenance || pc.SessionId != null) throw new ApiError(409, "Máy đang bận hoặc bảo trì.");
    if (await db.Upcoming(now).AnyAsync(b => (b.ComputerId == pc.Id || b.MemberId == input.MemberId)
        && b.Start < input.End && b.End > input.Start))
        throw new ApiError(409, "Máy hoặc thành viên đã có lịch trùng thời gian.");

    var booking = new Booking
    {
        ComputerId = pc.Id, MemberId = input.MemberId,
        Start = input.Start.ToUniversalTime(), End = input.End.ToUniversalTime()
    };
    db.Bookings.Add(booking);
    await db.SaveChangesAsync();
    return booking;
});
api.MapDelete("/bookings/{id:int}", async (int id, HttpContext http, Db db) =>
{
    var booking = await db.Bookings.FindAsync(id) ?? throw new ApiError(404, "Không tìm thấy lịch hẹn.");
    if (!http.IsStaff() && booking.MemberId != http.UserId())
        throw new ApiError(403, "Bạn chỉ được hủy lịch của mình.");
    if (booking.Status != "Reserved" || booking.End <= DateTimeOffset.UtcNow)
        throw new ApiError(409, "Lịch hẹn không còn hiệu lực.");
    booking.Status = "Cancelled";
    await db.SaveChangesAsync();
    return Results.NoContent();
});
routes.MapOccupancy();
app.MapGet("/internal/bookings/pending/{memberId:int}", async (int memberId, Db db, CancellationToken token) =>
{
    await gate.WaitAsync(token);
    try { return await db.Upcoming(DateTimeOffset.UtcNow).AnyAsync(b => b.MemberId == memberId, token); }
    finally { gate.Release(); }
});
app.Run();

static void ValidateTimes(DateTimeOffset start, DateTimeOffset end, DateTimeOffset now)
{
    // A datetime-local field rounded to minutes may be slightly behind now.
    if (start < now.AddMinutes(-2) || end <= start || end <= now)
        throw new ApiError(400, "Chọn giờ bắt đầu từ hiện tại và giờ kết thúc muộn hơn.");
    if ((end - start).TotalMinutes is < 15 or > 1440)
        throw new ApiError(400, "Thời lượng đặt máy từ 15 phút đến 24 giờ.");
}
