using Microsoft.EntityFrameworkCore;
using Hub36.Common;

namespace Hub36.Billing;

public static class Revenue
{
    private static readonly TimeSpan Vietnam = TimeSpan.FromHours(7);

    private record Sales(long Gaming, long Food)
    {
        public long Total => Gaming + Food;
    }

    public static async Task<IResult> Query(BillingDb db, DateOnly? from, DateOnly? to, int? year, int? month)
    {
        var today = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(Vietnam).DateTime);
        if (year is < 2 or > 9998 || month is < 1 or > 12 ||
            ((year.HasValue || month.HasValue) && (from.HasValue || to.HasValue)))
            throw new ApiError(400, "Chọn một tháng, một năm hoặc một khoảng ngày hợp lệ.");

        if (year.HasValue || month.HasValue)
        {
            var start = new DateOnly(year ?? today.Year, month ?? 1, 1);
            from = start;
            to = (month.HasValue ? start.AddMonths(1) : start.AddYears(1)).AddDays(-1);
        }
        var last = to ?? today;
        var first = from ?? new DateOnly(last.Year, last.Month, 1);
        if (last < first || first.Year < 2 || last.Year > 9998 || last.DayNumber - first.DayNumber > 3660)
            throw new ApiError(400, "Khoảng ngày không hợp lệ hoặc dài quá 10 năm.");

        var since = new DateTimeOffset(first.ToDateTime(TimeOnly.MinValue), Vietnam);
        var until = new DateTimeOffset(last.AddDays(1).ToDateTime(TimeOnly.MinValue), Vietnam);
        // All transaction timestamps are written in UTC. Book a refund on its actual posting day.
        var rows = await db.Transactions.AsNoTracking()
            .Where(t => t.CreatedAt >= since && t.CreatedAt < until && t.Type != "TopUp")
            .GroupBy(t => t.CreatedAt.AddHours(7).Date)
            .Select(g => new
            {
                Day = g.Key,
                Gaming = g.Sum(t => t.Type == "Gaming" ? (long)t.Amount : 0L),
                Food = g.Sum(t => t.Type == "Food" ? (long)t.Amount : t.Type == "Refund" ? -(long)t.Amount : 0L)
            }).ToListAsync();
        var byDay = rows.ToDictionary(r => DateOnly.FromDateTime(r.Day), r => new Sales(r.Gaming, r.Food));
        var days = Enumerable.Range(0, last.DayNumber - first.DayNumber + 1).Select(i =>
        {
            var date = first.AddDays(i);
            var sales = byDay.GetValueOrDefault(date, new Sales(0, 0));
            return new { date, sales.Gaming, sales.Food, sales.Total };
        }).ToArray();
        var totals = new Sales(days.Sum(d => d.Gaming), days.Sum(d => d.Food));
        return Results.Ok(new { totals.Gaming, totals.Food, totals.Total, days });
    }
}
