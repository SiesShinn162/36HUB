using Microsoft.EntityFrameworkCore;
using Hub36.Common;

namespace Hub36.Food;

public record CategoryInput(string Name);
public record ProductInput(string Name, string Category, int Price, int Stock, int? ExpectedStock = null);
public record ProductView(int Id, string Name, string Category, int Price, int Stock);

public sealed class Catalog(FoodDb db)
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/categories", (FoodDb db) => db.Categories.AsNoTracking().OrderBy(c => c.Id).ToListAsync());
        api.MapGet("/products", (FoodDb db) => db.Products.AsNoTracking().OrderBy(p => p.Id)
            .Select(p => new ProductView(p.Id, p.Name, p.Category.Name, p.Price, p.Stock)).ToListAsync());

        var admin = api.MapGroup("").RequireAuthorization("Admin");
        admin.MapGet("/products/top", TopProducts);
        admin.MapPost("/categories", (CategoryInput input, Catalog catalog) => catalog.SaveCategory(null, input));
        admin.MapPut("/categories/{id:int}", (int id, CategoryInput input, Catalog catalog) => catalog.SaveCategory(id, input));
        admin.MapDelete("/categories/{id:int}", (int id, Catalog catalog) => catalog.DeleteCategory(id));
        admin.MapPost("/products", (ProductInput input, Catalog catalog) => catalog.SaveProduct(null, input));
        admin.MapPut("/products/{id:int}", (int id, ProductInput input, Catalog catalog) => catalog.SaveProduct(id, input));
        admin.MapDelete("/products/{id:int}", (int id, Catalog catalog) => catalog.DeleteProduct(id));
    }

    private static string CategoryName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > 60)
            throw new ApiError(400, "Tên danh mục cần từ 1 đến 60 ký tự.");
        return value.Trim();
    }

    private async Task<Category> SaveCategory(int? id, CategoryInput input)
    {
        var name = CategoryName(input.Name);
        if (await db.Categories.AnyAsync(c => c.Name == name && c.Id != id))
            throw new ApiError(409, "Danh mục này đã tồn tại.");
        var category = id is null ? new Category { Name = name } :
            await db.Categories.FindAsync(id) ?? throw new ApiError(404, "Không tìm thấy danh mục.");
        if (id is null) db.Categories.Add(category);
        category.Name = name;
        await db.SaveChangesAsync();
        return category;
    }

    private async Task<IResult> DeleteCategory(int id)
    {
        var category = await db.Categories.FindAsync(id) ?? throw new ApiError(404, "Không tìm thấy danh mục.");
        if (await db.Products.AnyAsync(p => p.CategoryId == id))
            throw new ApiError(409, "Hãy chuyển các món sang danh mục khác trước khi xóa.");
        db.Categories.Remove(category);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private async Task<ProductView> SaveProduct(int? id, ProductInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Name) || input.Name.Trim().Length > 100 ||
            input.Price is <= 0 or > 100_000_000 || input.Stock is < 0 or > 1_000_000)
            throw new ApiError(400, "Tên món, giá bán hoặc số lượng tồn kho không hợp lệ.");
        var name = input.Name.Trim();
        var categoryName = CategoryName(input.Category);
        if (await db.Products.AnyAsync(p => p.Name == name && p.Id != id))
            throw new ApiError(409, "Tên món đã tồn tại.");
        var category = await db.Categories.SingleOrDefaultAsync(c => c.Name == categoryName)
            ?? db.Categories.Add(new Category { Name = categoryName }).Entity;
        var product = id is null ? new Product { Name = name, Category = category } :
            await db.Products.FindAsync(id) ?? throw new ApiError(404, "Không tìm thấy món.");
        if (id is null) db.Products.Add(product);
        else if (product.Stock != (input.ExpectedStock ?? input.Stock))
            throw new ApiError(409, "Tồn kho vừa thay đổi. Hãy mở lại món để kiểm tra trước khi lưu.");
        product.Name = name;
        product.Category = category;
        product.Price = input.Price;
        product.Stock = input.Stock;
        await db.SaveChangesAsync();
        return new(product.Id, product.Name, category.Name, product.Price, product.Stock);
    }

    private async Task<IResult> DeleteProduct(int id)
    {
        var product = await db.Products.FindAsync(id) ?? throw new ApiError(404, "Không tìm thấy món.");
        if (await db.OrderItems.AnyAsync(i => i.ProductId == id &&
            (i.Order.Status == "Pending" || i.Order.Status == "Preparing")))
            throw new ApiError(409, "Còn đơn đang xử lý có món này.");
        db.Products.Remove(product);
        await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> TopProducts(FoodDb db, DateOnly? from, DateOnly? to)
    {
        if (from is { Year: < 2 or > 9998 } || to is { Year: < 2 or > 9998 } || from > to)
            throw new ApiError(400, "Khoảng ngày không hợp lệ.");
        var items = db.OrderItems.AsNoTracking().Where(item => item.Order.Status == "Delivered");
        var vietnam = TimeSpan.FromHours(7);
        if (from is DateOnly first)
        {
            var since = new DateTimeOffset(first.ToDateTime(TimeOnly.MinValue), vietnam);
            items = items.Where(item => item.Order.CreatedAt >= since);
        }
        if (to is DateOnly last)
        {
            var until = new DateTimeOffset(last.AddDays(1).ToDateTime(TimeOnly.MinValue), vietnam);
            items = items.Where(item => item.Order.CreatedAt < until);
        }
        var sales = await items
            .GroupBy(item => item.ProductId)
            .Select(g => new
            {
                Id = g.Key, Name = g.OrderByDescending(i => i.Id).Select(i => i.Name).First(),
                Category = g.OrderByDescending(i => i.Id).Select(i => i.Category).First(),
                Quantity = g.Sum(i => (long)i.Quantity), Revenue = g.Sum(i => (long)i.Quantity * i.Price)
            }).OrderByDescending(x => x.Quantity).ThenByDescending(x => x.Revenue).ToListAsync();
        return Results.Ok(sales);
    }
}
