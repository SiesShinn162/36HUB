using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Hub36.Common;
using Hub36.Identity;
using System.Text.RegularExpressions;

var builder = WebApplication.CreateBuilder(args);
builder.AddHub36<Accounts>("Identity");
builder.Services.AddScoped<RoleLookup>(provider => id => provider.GetRequiredService<Accounts>()
    .Members.Where(m => m.Id == id).Select(m => new RoleState(m.Role, m.RoleVersion)).SingleOrDefaultAsync());
builder.Services.AddSingleton<IPasswordHasher<Member>, PasswordHasher<Member>>();
var app = builder.Build();
app.UseHub36();
bool demo = app.Configuration.GetValue<bool>("Demo");
var hasher = app.Services.GetRequiredService<IPasswordHasher<Member>>();
await app.InitDb<Accounts>(db => db.Seed(demo, hasher, app.Configuration["AdminPassword"]));

app.MapGet("/api/auth/config", () => new { demo });
app.MapPost("/api/auth/login", async (Credentials input, Accounts db, SymmetricSecurityKey key) =>
{
    var username = Normalize(input.Username);
    var member = await db.Members.SingleOrDefaultAsync(m => m.Username == username);
    if (member is null || (!demo && input.Password is Accounts.DemoPassword or Accounts.PreviousDemoPassword) ||
        string.IsNullOrEmpty(input.Password) || input.Password.Length > 128 ||
        hasher.VerifyHashedPassword(member, member.PasswordHash, input.Password) == PasswordVerificationResult.Failed)
        throw new ApiError(401, "Tên đăng nhập hoặc mật khẩu chưa đúng.");
    return new { token = key.CreateToken(app.Configuration, member.Id, member.Role, member.RoleVersion), user = await Find(db, member.Id) };
});

app.MapPost("/api/auth/register", async (Registration input, Accounts db, SymmetricSecurityKey key) =>
{
    var username = Normalize(input.Username);
    if (!Regex.IsMatch(username, @"\A[a-z0-9_.-]{3,32}\z"))
        throw new ApiError(400, "Tên đăng nhập cần 3–32 ký tự gồm chữ không dấu, số, dấu chấm, gạch dưới hoặc gạch ngang.");
    if (string.IsNullOrWhiteSpace(input.Password) || input.Password.Length is < 8 or > 128)
        throw new ApiError(400, "Mật khẩu cần có từ 8 đến 128 ký tự.");
    if (!demo && input.Password is Accounts.DemoPassword or Accounts.PreviousDemoPassword)
        throw new ApiError(400, "Vui lòng chọn mật khẩu khác mật khẩu mẫu.");
    if (!demo && username == "admin")
        throw new ApiError(409, "Tên đăng nhập này dành cho quản trị viên.");
    var (name, phone) = ValidateProfile(input.Name, input.Phone);
    if (await db.Members.AnyAsync(m => m.Username == username))
        throw new ApiError(409, "Tên đăng nhập đã được sử dụng.");

    var member = new Member { Username = username, Name = name, Phone = phone };
    member.PasswordHash = hasher.HashPassword(member, input.Password);
    db.Members.Add(member);
    await db.SaveChangesAsync();
    return new { token = key.CreateToken(app.Configuration, member.Id, member.Role, member.RoleVersion), user = await Find(db, member.Id) };
});

app.MapGet("/api/auth/me", (Accounts db, HttpContext ctx) => Find(db, ctx.UserId())).RequireAuthorization();
app.MapGet("/internal/members/{id:int}/role", async (int id, RoleLookup lookup) => await lookup(id) ?? throw Missing());
app.MapGet("/internal/members/{id:int}", (int id, Accounts db) =>
{
    RoleChange.Check(id);
    return Find(db, id);
});
var members = app.MapGroup("/api/members").RequireAuthorization();
members.MapGet("", (Accounts db, HttpContext ctx) => db.Users(ctx.IsStaff() ? null : ctx.UserId()).ToListAsync());
members.MapGet("/{id:int}", (int id, Accounts db, HttpContext ctx) =>
{
    if (!ctx.IsStaff() && id != ctx.UserId()) throw new ApiError(403, "Bạn chỉ có thể xem tài khoản của mình.");
    return Find(db, id);
});
members.MapPut("/{id:int}", async (int id, ProfileEdit input, Accounts db, HttpContext ctx, PeerClient peers) =>
{
    var member = await db.Members.FindAsync(id) ?? throw Missing();
    if (input.Role is not ("Admin" or "Staff" or "Customer"))
        throw new ApiError(400, "Vai trò không hợp lệ.");
    if (id == ctx.UserId() && input.Role != member.Role)
        throw new ApiError(409, "Bạn không thể tự thay đổi vai trò của mình.");
    using var change = input.Role != member.Role ? new RoleChange(id) : null;
    if (member.Role == "Customer" && change != null)
    {
        if (await peers.Get<bool>("Session", $"/internal/sessions/open/{id}"))
            throw new ApiError(409, "Hãy kết thúc phiên chơi trước khi đổi vai trò.");
        if (await peers.Get<bool>("Computer", $"/internal/bookings/pending/{id}"))
            throw new ApiError(409, "Hãy xử lý lịch đặt máy trước khi đổi vai trò.");
    }
    if (!await db.Tiers.AnyAsync(t => t.Id == input.TierId))
        throw new ApiError(400, "Hạng thành viên không hợp lệ.");
    (member.Name, member.Phone) = ValidateProfile(input.Name, input.Phone, allowEmptyPhone: member.Phone.Length == 0);
    if (change != null) member.RoleVersion++;
    member.Role = input.Role;
    member.TierId = input.TierId;
    await db.SaveChangesAsync();
    return await Find(db, id);
}).RequireAuthorization("Admin");

app.MapGet("/api/tiers", (Accounts db) => db.Tiers.OrderBy(t => t.Id).ToListAsync()).RequireAuthorization();
app.MapPut("/api/tiers/{id:int}", async (int id, TierEdit input, Accounts db) =>
{
    var tier = await db.Tiers.FindAsync(id) ?? throw new ApiError(404, "Không tìm thấy hạng thành viên.");
    if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > 40 || input.Discount is < 0 or > 100)
        throw new ApiError(400, "Tên hạng cần 1–40 ký tự và ưu đãi phải nằm trong khoảng 0–100%.");
    tier.Name = input.Name.Trim();
    tier.Discount = input.Discount;
    await db.SaveChangesAsync();
    return tier;
}).RequireAuthorization("Admin");
app.Run();

static string Normalize(string? value) => value?.Trim().ToLowerInvariant() ?? "";
static ApiError Missing() => new(404, "Không tìm thấy thành viên.");
static async Task<User> Find(Accounts db, int id) => await db.Users(id).SingleOrDefaultAsync() ?? throw Missing();

static (string Name, string Phone) ValidateProfile(string? name, string? phone, bool allowEmptyPhone = false)
{
    if (name?.Trim().Length is null or < 2 or > 80)
        throw new ApiError(400, "Họ tên cần có từ 2 đến 80 ký tự.");
    if (allowEmptyPhone && string.IsNullOrWhiteSpace(phone))
        return (name.Trim(), "");
    if (phone is null || !Regex.IsMatch(phone.Trim(), @"\A\+?[0-9]{9,12}\z"))
        throw new ApiError(400, "Số điện thoại cần 9–12 chữ số.");
    return (name.Trim(), phone.Trim());
}

// One Identity instance. Block new admissions while waiting for writes already
// in progress in Session and Computer. Never block their token validation.
sealed class RoleChange : IDisposable
{
    static readonly System.Collections.Concurrent.ConcurrentDictionary<int, byte> Pending = new();
    readonly int id;
    static ApiError Busy() => new(409, "Tài khoản đang đổi vai trò. Vui lòng thử lại.");
    public RoleChange(int memberId)
    {
        id = memberId;
        if (!Pending.TryAdd(id, 0)) throw Busy();
    }
    public static void Check(int id)
    {
        if (Pending.ContainsKey(id)) throw Busy();
    }
    public void Dispose() => Pending.TryRemove(id, out _);
}
