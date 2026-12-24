using Microsoft.EntityFrameworkCore;
using Hub36.Common;

namespace Hub36.Food;

public record AddOrder(int MemberId, Selection[] Items, int? SessionId = null, Guid? RequestId = null);
public record Selection(int ProductId, int Quantity, int? ExpectedPrice = null);
public record ChangeStatus(string Status);
public record ActiveSession(int Id, int MemberId, string ComputerId, int Cost);
public record Wallet(int Balance);
public record ItemView(int ProductId, string Name, int Quantity, int Price);
public record OrderView(int Id, int SessionId, int MemberId, string ComputerId, int Total, DateTimeOffset CreatedAt,
    string Status, IEnumerable<ItemView> Items);

public sealed class Orders(FoodDb db, PeerClient peers)
{
    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/orders", (Orders orders, HttpContext user) => orders.List(user));
        api.MapPost("/orders", (AddOrder input, Orders orders, HttpContext user) => orders.Place(input, user));
        api.MapPatch("/orders/{id:int}/status", (int id, ChangeStatus next, Orders orders) =>
            orders.Change(id, next.Status)).RequireAuthorization("Staff");
    }

    private static OrderView View(Order order) =>
        new(order.Id, order.SessionId, order.MemberId, order.ComputerId, order.Total, order.CreatedAt, order.Status,
            order.Items.OrderBy(i => i.Id).Select(i => new ItemView(i.ProductId, i.Name, i.Quantity, i.Price)));

    private async Task<IEnumerable<OrderView>> List(HttpContext user)
    {
        var query = db.Orders.AsNoTracking().Where(o => o.Action != "Charge");
        if (!user.IsStaff())
        {
            var id = user.UserId();
            query = query.Where(o => o.MemberId == id);
        }
        var orders = await query.Include(o => o.Items).OrderByDescending(o => o.CreatedAt).ToListAsync();
        return orders.Select(View);
    }

    private async Task<OrderView> Place(AddOrder input, HttpContext user)
    {
        if (!user.IsStaff() && user.UserId() != input.MemberId)
            throw new ApiError(403, "Bạn chỉ có thể gọi món cho phiên của mình.");
        if (input.MemberId <= 0 || input.Items is null or { Length: 0 or > 100 } ||
            input.Items.Any(i => i is null || i.ProductId <= 0 || i.Quantity is <= 0 or > 10000))
            throw new ApiError(400, "Hãy chọn món và số lượng hợp lệ.");
        if (input.RequestId == Guid.Empty)
            throw new ApiError(400, "Mã yêu cầu gọi món không hợp lệ.");
        var selections = input.Items.ToLookup(i => i.ProductId);
        if (input.RequestId is Guid requestId)
        {
            var previous = await db.Orders.Include(o => o.Items)
                .SingleOrDefaultAsync(o => o.MemberId == input.MemberId && o.RequestId == requestId);
            if (previous is not null)
            {
                if ((input.SessionId.HasValue && previous.SessionId != input.SessionId) ||
                    previous.Items.Count != selections.Count ||
                    previous.Items.Any(line =>
                    {
                        var group = selections[line.ProductId];
                        return line.Quantity != group.Sum(i => i.Quantity) ||
                            group.Any(i => i.ExpectedPrice.HasValue && i.ExpectedPrice != line.Price);
                    }))
                    throw new ApiError(409, "Mã yêu cầu đã dùng cho đơn khác.");
                if (previous.Action == "Charge") await Settle(previous);
                return View(previous);
            }
        }
        if (await db.Orders.AnyAsync(o => o.MemberId == input.MemberId && o.Action != null))
            throw new ApiError(409, "Đơn trước đang chờ xác nhận thanh toán. Vui lòng kiểm tra lại sau.");

        var session = await peers.Get<ActiveSession>("Session", $"/internal/sessions/active/{input.MemberId}");
        if (session.MemberId != input.MemberId || session.Cost < 0 || string.IsNullOrWhiteSpace(session.ComputerId))
            throw new ApiError(409, "Không xác định được phiên chơi của khách.");
        if (input.SessionId is int expected && session.Id != expected)
            throw new ApiError(409, "Phiên đã đổi. Hãy chọn lại phiên.");

        var ids = selections.Select(g => g.Key).ToArray();
        var products = await db.Products.Include(p => p.Category).Where(p => ids.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id);
        var items = new List<OrderItem>();
        foreach (var group in selections)
        {
            int id = group.Key;
            if (!products.TryGetValue(id, out var product)) throw new ApiError(404, "Món không còn trong thực đơn.");
            if (group.Any(i => i.ExpectedPrice.HasValue && i.ExpectedPrice != product.Price))
                throw new ApiError(409, $"{product.Name} đã đổi giá. Hãy kiểm tra lại đơn.");
            int quantity = group.Sum(i => i.Quantity);
            if (quantity > product.Stock) throw new ApiError(409, $"{product.Name} chỉ còn {product.Stock} phần.");
            if (quantity > 10000) throw new ApiError(400, "Số lượng vượt quá giới hạn mỗi món.");
            items.Add(new OrderItem
            {
                ProductId = id, Name = product.Name, Category = product.Category.Name,
                Price = product.Price, Quantity = quantity
            });
            product.Stock -= quantity;
        }
        var total = items.Sum(i => (long)i.Price * i.Quantity);
        var wallet = await peers.Get<Wallet>("Billing", $"/internal/wallets/{input.MemberId}");
        if (total + session.Cost > wallet.Balance)
            throw new ApiError(409, "Số dư không đủ trả cả tiền món và giờ chơi hiện tại.");

        var order = new Order
        {
            SessionId = session.Id, MemberId = session.MemberId, RequestId = input.RequestId,
            ComputerId = session.ComputerId, GamingCost = session.Cost,
            Items = items, Total = (int)total, Action = "Charge"
        };
        db.Orders.Add(order);
        // Commit stock and the charge request together. Never hold a SQL transaction across HTTP.
        await db.SaveChangesAsync();
        await Settle(order);
        return View(order);
    }

    private async Task<OrderView> Change(int id, string status)
    {
        var order = await db.Orders.Include(o => o.Items).SingleOrDefaultAsync(o => o.Id == id)
            ?? throw new ApiError(404, "Không tìm thấy đơn.");
        if (order.Action != null) throw new ApiError(409, "Đơn đang chờ xác nhận thanh toán.");
        switch (order.Status, status)
        {
            case ("Pending", "Preparing"):
            case ("Preparing", "Delivered"):
                order.Status = status;
                await db.SaveChangesAsync();
                break;
            case ("Pending" or "Preparing", "Cancelled"):
                order.Action = "Refund";
                await db.SaveChangesAsync();
                await Settle(order);
                break;
            default:
                throw new ApiError(409, "Không thể chuyển đơn sang trạng thái này.");
        }
        return View(order);
    }

    public async Task Settle(Order order)
    {
        bool refund = order.Action == "Refund";
        try
        {
            await peers.Post<Wallet>("Billing", "/internal/payments", new
            {
                order.MemberId,
                amount = order.Total,
                type = refund ? "Refund" : "Food",
                reference = (refund ? "refund:food:" : "food:") + order.Id,
                description = (refund ? "Hoàn đơn" : "Đơn") + $" #{order.Id} · {order.ComputerId}",
                minimumBalance = refund ? 0 : order.GamingCost,
                items = order.Items.Select(item => new { item.Name, item.Price, item.Quantity })
            });
        }
        catch (ApiError ex) when (ex.Status is 400 or 404 or 409 or 422)
        {
            // A definitive rejection never charges the customer. Release reserved
            // items on a failed sale, or leave the original paid order in place.
            if (!refund)
            {
                await Restock(order);
                db.Orders.Remove(order);
            }
            order.Action = null;
            await db.SaveChangesAsync();
            throw;
        }
        catch (ApiError)
        {
            // A timeout can occur after the debit. Only replay the original key.
            throw new ApiError(503, $"Đang xác minh thanh toán đơn #{order.Id}. Vui lòng kiểm tra lại trước khi thử tiếp.");
        }
        if (refund)
        {
            await Restock(order);
            order.Status = "Cancelled";
        }
        order.Action = null;
        await db.SaveChangesAsync();
    }

    private async Task Restock(Order order)
    {
        foreach (var item in order.Items)
        {
            var product = await db.Products.FindAsync(item.ProductId)
                ?? throw new InvalidOperationException($"Thiếu món {item.ProductId} của đơn {order.Id}.");
            product.Stock = checked(product.Stock + item.Quantity);
        }
    }
}
