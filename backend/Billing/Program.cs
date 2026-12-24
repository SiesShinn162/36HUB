using Microsoft.EntityFrameworkCore;
using Hub36.Billing;
using Hub36.Common;

var builder = WebApplication.CreateBuilder(args);
builder.AddHub36<BillingDb>("Billing");
builder.Services.AddScoped<Ledger>();
var app = builder.Build();
app.UseHub36();
bool demo = app.Configuration.GetValue<bool>("Demo");
await app.InitDb<BillingDb>(db => demo ? Seed.Demo(db) : Task.CompletedTask);

app.MapGet("/internal/wallets/{memberId:int}", (int memberId, Ledger ledger) => ledger.Read(memberId));
app.MapPost("/internal/payments", (Payment request, Ledger ledger) => ledger.Apply(request));

var api = app.MapGroup("/api").RequireAuthorization();
api.MapGet("/wallets", async (HttpContext context, BillingDb db, Ledger ledger) =>
{
    if (!context.IsStaff()) return new[] { await ledger.Read(context.UserId()) };
    return await db.Wallets.AsNoTracking().OrderBy(w => w.MemberId)
        .Select(w => new WalletView(w.MemberId, w.Balance)).ToArrayAsync();
});
api.MapGet("/wallets/{memberId:int}", (int memberId, HttpContext context, Ledger ledger) =>
{
    if (!context.IsStaff() && context.UserId() != memberId)
        throw new ApiError(403, "Bạn chỉ có thể xem ví của mình.");
    return ledger.Read(memberId);
});
api.MapPost("/wallets/topup", (TopUp request, Ledger ledger) => ledger.TopUp(request, "Nạp tiền tại quầy"))
    .RequireAuthorization("Staff");
api.MapPost("/wallets/me/topup", (SelfTopUp request, HttpContext context, Ledger ledger) =>
{
    if (!demo) throw new ApiError(403, "Vui lòng nạp tiền tại quầy.");
    return ledger.TopUp(new TopUp(context.UserId(), request.Amount, request.RequestId), "Tự nạp");
}).RequireAuthorization(policy => policy.RequireRole("Customer"));
api.MapPost("/payments", (Checkout sale, Ledger ledger) => ledger.SettleSession(sale)).RequireAuthorization("Staff");

static IQueryable<WalletTransaction> History(BillingDb db, HttpContext context)
{
    int memberId = context.UserId();
    var all = db.Transactions.AsNoTracking();
    return (context.IsStaff() ? all : all.Where(t => t.MemberId == memberId))
        .OrderByDescending(t => t.CreatedAt).ThenByDescending(t => t.Id);
}

api.MapGet("/transactions", (BillingDb db, HttpContext context) => History(db, context)
    .Select(t => new { t.Id, t.MemberId, t.Type, t.Amount, t.Description, t.CreatedAt }).ToListAsync());
api.MapGet("/invoices", (BillingDb db, HttpContext context) => History(db, context)
    .Where(t => t.Type != "TopUp")
    .Select(t => new
    {
        t.Id, t.MemberId, t.Type, t.Amount, t.Description, t.CreatedAt, t.Reference,
        items = t.Items.OrderBy(i => i.Id).Select(i => new { i.Name, i.Quantity, i.Price })
    }).ToListAsync());
api.MapGet("/reports/revenue", Revenue.Query).RequireAuthorization("Admin");
app.Run();
