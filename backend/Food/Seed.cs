using Microsoft.EntityFrameworkCore;
using Hub36.Common;

namespace Hub36.Food;

internal static class Seed
{
    public static async Task Demo(FoodDb db)
    {
        if (await db.Orders.AnyAsync() || await db.Products.AnyAsync()) return;
        await using var transaction = await db.Database.BeginTransactionAsync();
        var food = new Category { Name = "Đồ ăn" };
        var combos = new Category { Name = "Combo" };
        var drinks = new Category { Name = "Đồ uống" };
        db.Categories.AddRange(food, combos, drinks);
        await db.SaveChangesAsync();
        Product[] menu =
        [
            new() { Name = DemoOrders.All[0].Product, Category = food, Price = DemoOrders.All[0].Price, Stock = 30 },
            new() { Name = DemoOrders.All[1].Product, Category = combos, Price = DemoOrders.All[1].Price, Stock = 24 },
            new() { Name = "Cơm rang", Category = food, Price = 40000, Stock = 18 },
            new() { Name = "Xúc xích", Category = food, Price = 15000, Stock = 40 },
            new() { Name = "Nước suối", Category = drinks, Price = 10000, Stock = 48 },
            new() { Name = "Coca-Cola", Category = drinks, Price = 15000, Stock = 36 },
            new() { Name = "Sting", Category = drinks, Price = 15000, Stock = 24 },
            new() { Name = "Cà phê sữa", Category = drinks, Price = 20000, Stock = 20 }
        ];
        db.Products.AddRange(menu);
        await db.SaveChangesAsync();

        // Billing demo references food:1 and food:2, in this order.
        foreach (var sample in DemoOrders.All)
        {
            var product = menu.Single(p => p.Name == sample.Product);
            product.Stock--;
            db.Orders.Add(new Order
            {
                SessionId = sample.Id, MemberId = sample.MemberId, ComputerId = sample.ComputerId,
                Status = sample.Id == 1 ? "Pending" : "Preparing", Total = product.Price,
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-sample.MinutesAgo),
                Items = [new OrderItem
                {
                    ProductId = product.Id, Name = product.Name, Category = product.Category.Name,
                    Quantity = 1, Price = product.Price
                }]
            });
            await db.SaveChangesAsync();
        }
        await transaction.CommitAsync();
    }
}
