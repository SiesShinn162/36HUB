using Microsoft.EntityFrameworkCore;
using Hub36.Common;
using Hub36.Food;

var builder = WebApplication.CreateBuilder(args);
builder.AddHub36<FoodDb>("Food");
builder.Services.AddScoped<Catalog>();
builder.Services.AddScoped<Orders>();
builder.Services.AddHostedService<PaymentRecovery>();
var app = builder.Build();
app.UseHub36();
await app.InitDb<FoodDb>(async db =>
{
    await db.EnsureOrderRequestIds();
    if (app.Configuration.GetValue<bool>("Demo")) await Seed.Demo(db);
});

var api = app.MapGroup("/api").RequireAuthorization();
api.AddEndpointFilter<FoodWrites>();
Catalog.Map(api);
Orders.Map(api);
// A checkout must wait for an admitted order to finish charging the wallet.
app.MapPost("/internal/orders/{sessionId:int}/pending", (int sessionId, FoodDb db) =>
    db.Orders.AnyAsync(o => o.SessionId == sessionId && o.Action == "Charge"))
    .AddEndpointFilter<FoodWrites>();
app.Run();
