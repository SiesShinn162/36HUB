using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Hub36.Food;

public sealed class FoodDb(DbContextOptions<FoodDb> options) : DbContext(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();

    // EnsureCreated initializes fresh stores. Add the nullable replay key to existing stores.
    public async Task EnsureOrderRequestIds()
    {
        await Database.ExecuteSqlRawAsync("""
            IF COL_LENGTH(N'dbo.Orders', N'RequestId') IS NULL
                ALTER TABLE [dbo].[Orders] ADD [RequestId] uniqueidentifier NULL
            """);
        await Database.ExecuteSqlRawAsync("""
            IF NOT EXISTS (SELECT 1 FROM sys.indexes
                WHERE object_id = OBJECT_ID(N'dbo.Orders') AND name = N'IX_Orders_MemberId_RequestId')
                CREATE UNIQUE INDEX [IX_Orders_MemberId_RequestId]
                    ON [dbo].[Orders] ([MemberId], [RequestId]) WHERE [RequestId] IS NOT NULL
            """);
    }
}

[Index(nameof(Name), IsUnique = true)]
public sealed class Category
{
    public int Id { get; set; }
    [MaxLength(60)] public required string Name { get; set; }
}

[Index(nameof(Name), IsUnique = true)]
public sealed class Product
{
    public int Id { get; set; }
    [MaxLength(100)] public required string Name { get; set; }
    public int CategoryId { get; set; }
    public required Category Category { get; set; }
    public int Price { get; set; }
    [ConcurrencyCheck]
    public int Stock { get; set; }
}

[Index(nameof(MemberId), nameof(CreatedAt))]
[Index(nameof(MemberId), nameof(RequestId), IsUnique = true)]
[Index(nameof(Action))]
public sealed class Order
{
    public int Id { get; set; }
    public required int SessionId { get; init; }
    public int MemberId { get; init; }
    public Guid? RequestId { get; init; }
    [MaxLength(50)] public required string ComputerId { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    [MaxLength(16)] public string Status { get; set; } = "Pending";
    public int Total { get; init; }
    public List<OrderItem> Items { get; init; } = [];

    // A durable marker lets the service resume between a local commit and the Billing response.
    [MaxLength(16)] public string? Action { get; set; }
    public int GamingCost { get; init; }
}

[Index(nameof(ProductId))]
public sealed class OrderItem
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;
    // Preserve the original name and price when a menu item is edited or removed.
    public int ProductId { get; init; }
    [MaxLength(100)] public required string Name { get; init; }
    [MaxLength(60)] public required string Category { get; init; }
    public int Price { get; init; }
    public int Quantity { get; init; }
}
