using Microsoft.EntityFrameworkCore;
using Hub36.Common;

namespace Hub36.Billing;

public sealed class Ledger(BillingDb db, PeerClient peers)
{
    // One process owns this database. Each update commits the wallet and receipt
    // in a single SaveChanges transaction. SQL also enforces unique references.
    private static readonly SemaphoreSlim Writes = new(1, 1);

    public async Task<WalletView> Read(int memberId)
    {
        var wallet = await db.Wallets.AsNoTracking().SingleOrDefaultAsync(w => w.MemberId == memberId);
        if (wallet is null) await CheckMember(memberId);
        return new(memberId, wallet?.Balance ?? 0);
    }

    private async Task CheckMember(int id)
    {
        if (id <= 0) throw new ApiError(400, "Mã thành viên không hợp lệ.");
        var member = await peers.Get<Member>("Identity", $"/internal/members/{id}");
        if (member.Id != id || member.Role != "Customer")
            throw new ApiError(400, "Hãy chọn tài khoản khách hàng.");
    }

    public async Task<WalletView> TopUp(TopUp request, string description)
    {
        if (request.Amount is < 1 or > 100_000_000)
            throw new ApiError(400, "Số tiền nạp phải từ 1 đến 100.000.000 đồng.");
        if (request.RequestId == Guid.Empty)
            throw new ApiError(400, "Mã yêu cầu nạp tiền không hợp lệ.");
        await CheckMember(request.MemberId);
        var reference = request.RequestId is { } requestId ? $"topup:request:{requestId:N}" : $"topup:{Guid.NewGuid():N}";
        await Writes.WaitAsync();
        try
        {
            var wallet = await db.Wallets.FindAsync(request.MemberId);
            if (request.RequestId.HasValue)
            {
                var recorded = await db.Transactions.AsNoTracking().SingleOrDefaultAsync(t => t.Reference == reference);
                if (recorded is not null)
                {
                    if (recorded.MemberId != request.MemberId || recorded.Type != "TopUp" ||
                        recorded.Amount != request.Amount || recorded.Description != description || wallet is null)
                        throw new ApiError(409, "Mã nạp tiền đã dùng cho giao dịch khác.");
                    return new(wallet.MemberId, wallet.Balance);
                }
            }
            if (wallet is null)
            {
                wallet = new Wallet { MemberId = request.MemberId };
                db.Wallets.Add(wallet);
            }
            if ((long)wallet.Balance + request.Amount > 1_000_000_000)
                throw new ApiError(409, "Số dư sau khi nạp vượt quá hạn mức ví.");
            wallet.Balance += request.Amount;
            db.Transactions.Add(new WalletTransaction
            {
                MemberId = request.MemberId, Amount = request.Amount, Type = "TopUp",
                Reference = reference, Description = description
            });
            await db.SaveChangesAsync();
            return new(wallet.MemberId, wallet.Balance);
        }
        finally { Writes.Release(); }
    }

    public async Task<WalletView> SettleSession(Checkout request)
    {
        if (request.MemberId <= 0 || request.SessionId <= 0)
            throw new ApiError(400, "Cần mã thành viên và mã phiên hợp lệ.");
        // Session owns the tariff, cutoff, payment reference and seat release.
        // Do not hold the wallet lock while Session calls back to Apply.
        await peers.Post<object>("Session", "/internal/sessions/checkout", request);
        return await Read(request.MemberId);
    }

    public async Task<WalletView> Apply(Payment payment)
    {
        if (payment.MemberId <= 0 || payment.Type is not ("Gaming" or "Food" or "Refund") ||
            payment.Amount < 0 || (payment.Type != "Gaming" && payment.Amount == 0) ||
            payment.MinimumBalance < 0 || string.IsNullOrWhiteSpace(payment.Reference) ||
            payment.Reference.Length > 120 || string.IsNullOrWhiteSpace(payment.Description) ||
            payment.Description.Length > 250)
            throw new ApiError(400, "Thông tin giao dịch không hợp lệ.");

        await Writes.WaitAsync();
        try
        {
            var wallet = await db.Wallets.FindAsync(payment.MemberId);
            if (wallet is null)
            {
                if (payment.Type != "Gaming" || payment.Amount != 0)
                    throw new ApiError(409, "Ví chưa có tiền. Vui lòng nạp thêm.");
                // A 100% tier discount does not require a prior top-up.
                await CheckMember(payment.MemberId);
                wallet = new Wallet { MemberId = payment.MemberId };
                db.Wallets.Add(wallet);
            }
            var recorded = await db.Transactions.AsNoTracking()
                .SingleOrDefaultAsync(t => t.Reference == payment.Reference);
            if (recorded is not null)
            {
                if (recorded.MemberId != payment.MemberId || recorded.Type != payment.Type ||
                    recorded.Amount != payment.Amount)
                    throw new ApiError(409, "Mã thanh toán đã dùng cho giao dịch khác.");
                return new(wallet.MemberId, wallet.Balance);
            }

            bool refund = payment.Type == "Refund";
            if (!refund && wallet.Balance - payment.Amount < payment.MinimumBalance)
                throw new ApiError(409, payment.MinimumBalance == 0
                    ? "Số dư không đủ. Vui lòng nạp thêm tiền."
                    : "Số dư không đủ trả cả tiền món và giờ chơi hiện tại.");
            if (refund && (long)wallet.Balance + payment.Amount > int.MaxValue)
                throw new ApiError(409, "Số dư sau hoàn tiền vượt quá hạn mức ví.");

            var lines = refund ? await OriginalItems(payment) : InvoiceLines(payment);
            wallet.Balance += refund ? payment.Amount : -payment.Amount;
            db.Transactions.Add(new WalletTransaction
            {
                MemberId = wallet.MemberId, Type = payment.Type, Amount = payment.Amount,
                Reference = payment.Reference, Description = payment.Description.Trim(), Items = lines
            });
            await db.SaveChangesAsync();
            return new(wallet.MemberId, wallet.Balance);
        }
        finally { Writes.Release(); }
    }

    private static List<InvoiceItem> InvoiceLines(Payment payment)
    {
        var lines = payment.Items ?? [new Line(payment.Description.Trim(), 1, payment.Amount)];
        if (lines.Length is 0 or > 100 ||
            lines.Any(line => line is null || string.IsNullOrWhiteSpace(line.Name) ||
                line.Name.Length > 250 || line.Price < 0 || line.Quantity is <= 0 or > 10000) ||
            lines.Sum(line => (long)line.Price * line.Quantity) != payment.Amount)
            throw new ApiError(400, "Chi tiết hóa đơn không khớp tổng tiền.");
        return lines.Select(i => new InvoiceItem { Name = i.Name, Price = i.Price, Quantity = i.Quantity }).ToList();
    }

    private async Task<List<InvoiceItem>> OriginalItems(Payment refund)
    {
        // Exactly one legal refund key for each food sale.
        if (!refund.Reference.StartsWith("refund:food:", StringComparison.Ordinal))
            throw new ApiError(400, "Cần mã hoàn tiền của đơn món.");
        string saleKey = refund.Reference["refund:".Length..];
        var sale = await db.Transactions.AsNoTracking().Include(t => t.Items)
            .SingleOrDefaultAsync(t => t.Reference == saleKey && t.Type == "Food");
        if (sale is null || sale.MemberId != refund.MemberId || sale.Amount != refund.Amount)
            throw new ApiError(409, "Thông tin hoàn tiền không khớp đơn đã thu.");
        return sale.Items.Select(i => new InvoiceItem { Name = i.Name, Price = i.Price, Quantity = i.Quantity }).ToList();
    }
}
