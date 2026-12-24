using Microsoft.EntityFrameworkCore;
using Hub36.Common;

namespace Hub36.Billing;

internal static class Seed
{
    public static async Task Demo(BillingDb db)
    {
        if (await db.Wallets.AnyAsync()) return;
        db.Wallets.Add(new Wallet { MemberId = 3 });
        var time = DateTimeOffset.UtcNow;
        for (int id = 4; id <= 5; id++)
        {
            var wallet = new Wallet { MemberId = id, Balance = 150000 };
            db.Wallets.Add(wallet);
            db.Transactions.Add(new WalletTransaction
            {
                MemberId = id, Amount = wallet.Balance, Type = "TopUp",
                Reference = $"demo:{id}", Description = "Nạp tiền tại quầy", CreatedAt = time.AddDays(-1)
            });
            // Match the two demo orders in Food, including their refund references.
            foreach (var sample in DemoOrders.All.Where(o => o.MemberId == id))
            {
                int orderId = sample.Id;
                int amount = sample.Price;
                wallet.Balance -= amount;
                db.Transactions.Add(new WalletTransaction
                {
                    MemberId = id, Amount = amount, Type = "Food",
                    Reference = $"food:{orderId}",
                    Description = $"Đơn #{orderId} · {sample.ComputerId}",
                    CreatedAt = time.AddMinutes(-sample.MinutesAgo),
                    Items = [new InvoiceItem { Name = sample.Product, Quantity = 1, Price = amount }]
                });
            }
        }
        await db.SaveChangesAsync();
    }
}
