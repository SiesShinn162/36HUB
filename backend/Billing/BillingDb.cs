using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;

namespace Hub36.Billing;

public sealed class BillingDb(DbContextOptions<BillingDb> options) : DbContext(options)
{
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<WalletTransaction> Transactions => Set<WalletTransaction>();
}

public sealed class Wallet
{
    [Key, DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int MemberId { get; init; }
    [ConcurrencyCheck]
    public int Balance { get; set; }
}

[Index(nameof(Reference), IsUnique = true)]
[Index(nameof(MemberId), nameof(CreatedAt))]
[Index(nameof(CreatedAt))]
public sealed class WalletTransaction
{
    public int Id { get; set; }
    public int MemberId { get; init; }
    [MaxLength(16)] public required string Type { get; init; }
    public int Amount { get; init; }
    [MaxLength(120)] public required string Reference { get; init; }
    [MaxLength(250)] public required string Description { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
    public List<InvoiceItem> Items { get; init; } = [];
}

// Snapshot the product and price so an invoice survives menu changes.
public sealed class InvoiceItem
{
    public int Id { get; set; }
    [MaxLength(250)] public required string Name { get; init; }
    public int Quantity { get; init; }
    public int Price { get; init; }
}

public record TopUp(int MemberId, int Amount, Guid? RequestId = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record SelfTopUp(int Amount, Guid? RequestId = null);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public record Checkout(int MemberId, int SessionId);
public record Payment(int MemberId, int Amount, string Type, string Reference, string Description,
    int MinimumBalance = 0, Line[]? Items = null);
public record Line(string Name, int Quantity, int Price);
public record WalletView(int MemberId, int Balance);
public record Member(int Id, string Role);
