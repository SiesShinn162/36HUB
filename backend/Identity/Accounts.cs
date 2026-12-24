using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Hub36.Identity;

[Index(nameof(Username), IsUnique = true)]
public class Member
{
    public int Id { get; set; }
    [MaxLength(32)] public required string Username { get; set; }
    public string PasswordHash { get; set; } = "";
    [MaxLength(80)] public required string Name { get; set; }
    [MaxLength(13)] public required string Phone { get; set; }
    [MaxLength(12)] public string Role { get; set; } = "Customer";
    [ConcurrencyCheck] public int RoleVersion { get; set; }
    public int TierId { get; set; } = 1;
    public Tier Tier { get; set; } = null!;
}

[Index(nameof(Name), IsUnique = true)]
public class Tier
{
    [DatabaseGenerated(DatabaseGeneratedOption.None)] public int Id { get; set; }
    [MaxLength(40)] public required string Name { get; set; }
    public int Discount { get; set; }
}

public record User(int Id, string Username, string Name, string Phone, string Role,
    int TierId, string TierName, int Discount);
public record Credentials(string Username, string Password);
public record Registration(string Username, string Password, string Name, string Phone);
public record ProfileEdit(string Name, string Phone, string Role, int TierId);
public record TierEdit(string Name, int Discount);

public class Accounts(DbContextOptions<Accounts> options) : DbContext(options)
{
    public const string DemoPassword = "36HUB@123";
    public const string PreviousDemoPassword = "NetHub@123";
    public DbSet<Member> Members => Set<Member>();
    public DbSet<Tier> Tiers => Set<Tier>();
    public IQueryable<User> Users(int? id = null) => Members.AsNoTracking()
        .Where(m => id == null || m.Id == id).OrderBy(m => m.Id).Select(m => new User(
        m.Id, m.Username, m.Name, m.Phone, m.Role, m.TierId, m.Tier.Name, m.Tier.Discount));

    public async Task Seed(bool demo, IPasswordHasher<Member> hasher, string? adminPassword)
    {
        // EnsureCreated does not upgrade existing demo databases.
        await Database.ExecuteSqlRawAsync("""
            IF COL_LENGTH(N'dbo.Members', N'RoleVersion') IS NULL
                ALTER TABLE [dbo].[Members] ADD [RoleVersion] int NOT NULL DEFAULT(0)
            """);
        if (!await Tiers.AnyAsync())
            Tiers.AddRange(new Tier { Id = 1, Name = "Đồng" },
                new Tier { Id = 2, Name = "Bạc", Discount = 5 },
                new Tier { Id = 3, Name = "Vàng", Discount = 10 },
                new Tier { Id = 4, Name = "Kim cương", Discount = 15 });
        if (!demo)
        {
            if (string.IsNullOrEmpty(adminPassword) || await Members.AnyAsync(m => m.Role == "Admin")) return;
            if (adminPassword.Length is < 12 or > 128 || string.IsNullOrWhiteSpace(adminPassword))
                throw new InvalidOperationException("AdminPassword phải có từ 12 đến 128 ký tự.");
            var admin = new Member { Username = "admin", Name = "Quản trị viên", Phone = "", Role = "Admin" };
            admin.PasswordHash = hasher.HashPassword(admin, adminPassword);
            Members.Add(admin);
            return;
        }
        if (await Members.AnyAsync())
        {
            // Upgrade only the original demo fixtures that still use the published password.
            foreach (var m in await Members.Where(m => m.Id >= 1 && m.Id <= 25 && m.RoleVersion == 0).ToListAsync())
            {
                if (m.Username != LegacyDemoUsername(m.Id) ||
                    hasher.VerifyHashedPassword(m, m.PasswordHash, PreviousDemoPassword) == PasswordVerificationResult.Failed)
                    continue;
                m.PasswordHash = hasher.HashPassword(m, DemoPassword);
                m.RoleVersion++;
            }
            return;
        }

        (string Username, string Name, string Role, int TierId)[] accounts =
        [
            ("admin", "Đặng Duy Anh", "Admin", 1),
            ("staff", "Hoàng Mạnh Huy", "Staff", 1),
            ("huyhoang", "Phan Đào Huy Hoàng", "Customer", 1),
            ("ngochieu", "Trần Ngọc Hiếu", "Customer", 1),
            ("trunganh", "Phạm Hữu Trung Anh", "Customer", 2)
        ];
        foreach (var account in accounts)
        {
            var member = new Member
            {
                Username = account.Username,
                RoleVersion = 1,
                Name = account.Name,
                Phone = "",
                Role = account.Role,
                TierId = account.TierId
            };
            member.PasswordHash = hasher.HashPassword(member, DemoPassword);
            Members.Add(member);
        }
    }

    static string LegacyDemoUsername(int id) =>
        id switch { 1 => "admin", 2 => "staff", 3 => "demo", _ => $"khach{id:00}" };
}
