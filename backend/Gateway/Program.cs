using Hub36.Common;
using Hub36.Gateway;
using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Transforms;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    WebRootPath = Environment.GetEnvironmentVariable("WebRoot") ?? "wwwroot"
});
Dictionary<string, string[]> endpoints = new()
{
    ["Identity"] = ["auth", "members", "tiers"],
    ["Computer"] = ["computers", "bookings", "zones"],
    ["Session"] = ["sessions"],
    ["Food"] = ["categories", "products", "orders"],
    ["Billing"] = ["wallets", "transactions", "invoices", "reports", "payments"]
};
var clusters = new List<ClusterConfig>();
var routes = new List<RouteConfig>();
foreach (var (service, groups) in endpoints)
{
    clusters.Add(new ClusterConfig
    {
        ClusterId = service,
        Destinations = new Dictionary<string, DestinationConfig>
        {
            ["main"] = new() { Address = Services.Address(builder.Configuration, service) }
        }
    });
    foreach (string group in groups)
        routes.Add(new RouteConfig
        {
            RouteId = group,
            ClusterId = service,
            Match = new RouteMatch { Path = $"/api/{group}/{{**rest}}" }
        });
    routes.Add(new RouteConfig
    {
        RouteId = $"swagger-{service}",
        ClusterId = service,
        Match = new RouteMatch { Path = $"/docs/{service}/v1/swagger.json", Methods = ["GET"] }
    }.WithTransformPathSet("/swagger/v1/swagger.json"));
}
builder.Services.AddReverseProxy().LoadFromMemory(routes, clusters);
builder.Services.AddWalletSoap(builder.Configuration);

var app = builder.Build();
app.UseApiErrors();
app.Use(async (ctx, next) =>
{
    ctx.Request.Headers.Remove("X-Internal-Key");
    if (ctx.Request.Path.StartsWithSegments("/internal"))
        throw new ApiError(404, "Không tìm thấy tài nguyên.");
    await next();
});
app.UseSwaggerUI(ui =>
{
    ui.DocumentTitle = "36HUB · API";
    foreach (var service in endpoints.Keys)
        ui.SwaggerEndpoint($"/docs/{service}/v1/swagger.json", service);
});
app.MapGet("/health", () => new { status = "ok" });
app.MapWalletSoap();
app.MapReverseProxy();
if (File.Exists(Path.Combine(app.Environment.WebRootPath, "index.html")))
{
    app.UseDefaultFiles();
    app.UseStaticFiles();
    app.MapFallback("/api/{**rest}", () => Results.NotFound(new { message = "Không tìm thấy API." }));
    app.MapFallbackToFile("index.html");
}
await VisualStudioStartup.WaitForServices(app, endpoints.Keys);
app.Run();
