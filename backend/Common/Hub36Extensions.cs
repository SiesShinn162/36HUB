using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

namespace Hub36.Common;

public sealed record RoleState(string Role, int RoleVersion);
public delegate Task<RoleState?> RoleLookup(int memberId);

public static class Hub36Extensions
{
    const string Issuer = "36HUB.Identity";
    static string DatabasePrefix(IConfiguration config) =>
        config["DbPrefix"] is { Length: > 0 } prefix ? prefix :
        config.GetValue<bool>("Demo") ? "NetHubDemo36_v2_" : "NetHub36_v1_";

    static string Audience(IConfiguration config) => $"36HUB/{DatabasePrefix(config)}";

    public static void AddHub36<T>(this WebApplicationBuilder builder, string service) where T : DbContext
    {
        var config = builder.Configuration;
        var services = builder.Services;
        var prefix = DatabasePrefix(config);
        if (!Regex.IsMatch(prefix, @"\A[A-Za-z0-9_]{1,100}\z"))
            throw new InvalidOperationException("DbPrefix chỉ gồm chữ cái, số, gạch dưới và tối đa 100 ký tự.");
        var sql = new SqlConnectionStringBuilder(config["SqlConnection"] ??
            @"Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true")
        {
            InitialCatalog = prefix + service
        };
        if (config["SqlPassword"] is { Length: > 0 } password)
        {
            if (string.IsNullOrWhiteSpace(sql.UserID)) sql.UserID = sql.InitialCatalog;
            sql.Password = password;
        }
        services.AddDbContext<T>(options => options.UseSqlServer(sql.ConnectionString));

        var key = new SymmetricSecurityKey(Secret(config, "JwtKey"));
        var internalKey = Secret(config, "InternalKey");
        if (CryptographicOperations.FixedTimeEquals(key.Key, internalKey))
            throw new InvalidOperationException("JwtKey và InternalKey phải khác nhau.");
        services.AddSingleton(key);
        services.AddScoped<RoleLookup>(provider => async id =>
        {
            var peers = provider.GetRequiredService<PeerClient>();
            return await peers.Get<RoleState>("Identity", $"/internal/members/{id}/role");
        });
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = Issuer,
                ValidAudience = Audience(config),
                IssuerSigningKey = key,
                ValidateIssuerSigningKey = true,
                ValidateLifetime = true,
                ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                RoleClaimType = "role",
                NameClaimType = "sub",
                ClockSkew = TimeSpan.FromSeconds(10)
            };
            // A demoted employee must not retain access until their original token expires.
            options.Events.OnTokenValidated = async context =>
            {
                var principal = context.Principal!;
                var role = principal.FindFirstValue("role");
                if (!int.TryParse(principal.FindFirstValue("sub"), out int id) ||
                    !int.TryParse(principal.FindFirstValue("role_version"), out int version) ||
                    role is not ("Customer" or "Staff" or "Admin"))
                {
                    context.Fail("Thông tin đăng nhập không hợp lệ.");
                    return;
                }
                var lookup = context.HttpContext.RequestServices.GetRequiredService<RoleLookup>();
                if (new RoleState(role, version) != await lookup(id))
                    context.Fail("Vai trò đã thay đổi. Vui lòng đăng nhập lại.");
            };
        });
        services.AddAuthorization(options =>
        {
            options.AddPolicy("Staff", p => p.RequireRole("Staff", "Admin"));
            options.AddPolicy("Admin", p => p.RequireRole("Admin"));
        });
        services.AddHttpClient<PeerClient>(http => http.Timeout = TimeSpan.FromSeconds(15))
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo { Title = $"36HUB · {service}", Version = "v1" });
            options.DocInclusionPredicate((_, api) =>
                api.RelativePath?.StartsWith("api/", StringComparison.OrdinalIgnoreCase) == true);
            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT"
            });
            options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", document)] = []
            });
        });
    }

    static byte[] Secret(IConfiguration config, string name)
    {
        var bytes = Encoding.UTF8.GetBytes(config[name] ?? "");
        if (bytes.Length < 32) throw new InvalidOperationException($"Thiếu {name} (ít nhất 32 byte).");
        return bytes;
    }

    public static string CreateToken(this SymmetricSecurityKey key, IConfiguration config, int id, string role, int version)
    {
        var token = new JwtSecurityToken(Issuer, Audience(config),
            [new Claim("sub", id.ToString()), new Claim("role", role), new Claim("role_version", version.ToString())],
            expires: DateTime.UtcNow.AddHours(2),
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public static int UserId(this HttpContext context) =>
        int.TryParse(context.User.FindFirstValue("sub"), out int id) ? id :
            throw new ApiError(401, "Vui lòng đăng nhập lại.");
    public static bool IsAdmin(this HttpContext context) => context.User.IsInRole("Admin");
    public static bool IsStaff(this HttpContext context) => context.IsAdmin() || context.User.IsInRole("Staff");

    public static void UseHub36(this WebApplication app)
    {
        var internalKey = Secret(app.Configuration, "InternalKey");
        app.UseApiErrors();
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.StartsWithSegments("/internal") &&
                !CryptographicOperations.FixedTimeEquals(internalKey,
                    Encoding.UTF8.GetBytes(context.Request.Headers["X-Internal-Key"].ToString())))
                throw new ApiError(401, "Yêu cầu nội bộ không hợp lệ.");
            await next();
        });
        app.UseSwagger();
        app.UseSwaggerUI();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/health", () => new { status = "ok" });
    }

    public static void UseApiErrors(this WebApplication app)
    {
        app.UseStatusCodePages(async status =>
        {
            var response = status.HttpContext.Response;
            string message = response.StatusCode switch
            {
                401 => "Vui lòng đăng nhập lại.",
                403 => "Bạn không có quyền thực hiện thao tác này.",
                404 => "Không tìm thấy tài nguyên.",
                405 => "Phương thức không được hỗ trợ.",
                502 or 503 or 504 => "Dịch vụ tạm thời không phản hồi.",
                _ => "Yêu cầu không hợp lệ."
            };
            await response.WriteAsJsonAsync(new { message });
        });
        app.Use(async (context, next) =>
        {
            try { await next(); }
            catch (Exception ex) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
            {
                var (status, message) = ex switch
                {
                    ApiError err => (err.Status, err.Message),
                    BadHttpRequestException bad => (bad.StatusCode, "Dữ liệu gửi lên không hợp lệ."),
                    DbUpdateConcurrencyException => (409, "Dữ liệu đã thay đổi. Vui lòng thử lại."),
                    DbUpdateException { InnerException: SqlException { Number: 2601 or 2627 } } =>
                        (409, "Dữ liệu này đã tồn tại."),
                    _ => (500, "Không thể xử lý yêu cầu. Vui lòng thử lại.")
                };
                if (status == 500) app.Logger.LogError(ex, "Lỗi tại {Path}", context.Request.Path);
                context.Response.StatusCode = status;
                await context.Response.WriteAsJsonAsync(new { message });
            }
        });
    }

    public static async Task InitDb<T>(this WebApplication app, Func<T, Task> seed) where T : DbContext
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<T>();
        await db.Database.EnsureCreatedAsync();
        await seed(db);
        await db.SaveChangesAsync();
    }
}
