using Microsoft.EntityFrameworkCore;
using Hub36.Common;
using Hub36.Session;

var builder = WebApplication.CreateBuilder(args);
builder.AddHub36<Db>("Session");
builder.Services.AddSingleton<SessionGate>();
builder.Services.AddScoped<SessionManager>();
builder.Services.AddHostedService<Recovery>();
var app = builder.Build();
app.UseHub36();
await app.InitDb<Db>(db => db.Seed(app.Configuration.GetValue<bool>("Demo")));

var api = app.MapGroup("/api/sessions").RequireAuthorization();
api.MapGet("/", async (HttpContext http, Db db) =>
{
    var games = db.Games.AsNoTracking().Where(g => g.Segments.Any());
    if (!http.IsStaff()) games = games.Where(g => g.MemberId == http.UserId());
    var history = await games.Include(g => g.Segments).OrderByDescending(g => g.Id).ToListAsync();
    var now = DateTimeOffset.UtcNow;
    return history.Select(g => g.View(now)).ToArray();
});
api.MapGet("/{id:int}/cost", async (int id, int? simulateMinutes, HttpContext http, Db db) =>
{
    if (simulateMinutes != null && (!http.IsStaff() || !app.Configuration.GetValue<bool>("Demo")))
        throw new ApiError(403, "Chỉ nhân viên trong bản demo được mô phỏng giờ chơi.");
    var game = await AccessibleGame(id, http, db);
    return game.View(DateTimeOffset.UtcNow, simulateMinutes);
});
api.MapGet("/{id:int}/eligibility", async (int id, HttpContext http, Db db, PeerClient peers) =>
{
    var game = await AccessibleGame(id, http, db);
    var wallet = await peers.Get<Wallet>("Billing", $"/internal/wallets/{game.MemberId}");
    int cost = game.View(DateTimeOffset.UtcNow).Cost;
    var next = game.Current is { } current
        ? (await peers.Get<Quote>("Computer",
            $"/internal/computers/{current.ComputerId}?excludeMemberId={game.MemberId}")).NextStart
        : null;
    var (canContinue, reason) = game switch
    {
        { EndedAt: not null } => (false, "Phiên chơi đã kết thúc."),
        { Pending: true } => (false, "Đang xử lý phiên chơi."),
        _ when next <= DateTimeOffset.UtcNow => (false, "Đã đến lịch đặt tiếp theo. Hãy chuyển máy hoặc kết thúc phiên."),
        { Discount: 100 } => (true, "Miễn phí giờ chơi theo hạng thành viên."),
        _ when wallet.Balance <= cost => (false, "Vui lòng nạp thêm tiền để tiếp tục chơi."),
        _ => (true, "Số dư đủ để tiếp tục chơi.")
    };
    return new { canContinue, wallet.Balance, cost, reason, nextStart = next };
});

var staff = api.MapGroup("").RequireAuthorization("Staff");
staff.MapPost("/start", (Start input, SessionManager manager, SessionGate gate, CancellationToken token) =>
    gate.Run(() => manager.Open(input), token));
staff.MapPost("/transfer", (Transfer input, SessionManager manager, SessionGate gate, CancellationToken token) =>
    gate.Run(() => manager.Move(input), token));
staff.MapPost("/stop", (Stop input, SessionManager manager, SessionGate gate, CancellationToken token) =>
    gate.Run(() => manager.Close(input), token));

app.MapPost("/internal/sessions/checkout", (Checkout input, SessionManager manager, SessionGate gate, CancellationToken token) =>
    gate.Run(() => manager.Close(new Stop(input.SessionId, null), input.MemberId), token));
app.MapGet("/internal/sessions/open/{memberId:int}", (int memberId, Db db, SessionGate gate, CancellationToken token) =>
    gate.Run(() => db.Games.AnyAsync(g => g.MemberId == memberId && g.EndedAt == null), token));
app.MapGet("/internal/sessions/active/{memberId:int}", async (int memberId, Db db) =>
{
    var game = await db.Games.AsNoTracking().Include(g => g.Segments)
        .SingleOrDefaultAsync(g => g.MemberId == memberId && g.EndedAt == null);
    if (game == null || game.Pending) throw new ApiError(409, "Khách chưa có phiên chơi sẵn sàng để gọi món.");
    var active = game.View(DateTimeOffset.UtcNow);
    return new { active.Id, active.MemberId, active.ComputerId, active.Cost };
});
app.Run();

static async Task<Game> AccessibleGame(int id, HttpContext http, Db db)
{
    var game = await db.Games.AsNoTracking().Include(g => g.Segments).SingleOrDefaultAsync(g => g.Id == id)
        ?? throw new ApiError(404, "Không tìm thấy phiên chơi.");
    if (!http.IsStaff() && game.MemberId != http.UserId())
        throw new ApiError(403, "Bạn chỉ được xem phiên chơi của mình.");
    if (game.Segments.Count == 0) throw new ApiError(409, "Đang xác nhận máy.");
    return game;
}
