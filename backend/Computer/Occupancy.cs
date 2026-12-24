using Microsoft.EntityFrameworkCore;
using Hub36.Common;

namespace Hub36.Computer;

public record Claim(int SessionId, int MemberId, string ComputerId, string? PreviousId, int ExpectedRate);
public record Release(int SessionId, string ComputerId);

public static class Occupancy
{
    public static void MapOccupancy(this RouteGroupBuilder routes)
    {
        var group = routes.MapGroup("/internal/computers");
        group.MapGet("/{id}", async (string id, int? excludeMemberId, Db db) =>
        {
            var pc = await db.MachineById(id);
            var zone = await db.ZoneById(pc.Zone);
            var nextStart = await db.Upcoming(DateTimeOffset.UtcNow)
                .Where(b => b.ComputerId == pc.Id && (excludeMemberId == null || b.MemberId != excludeMemberId))
                .MinAsync(b => (DateTimeOffset?)b.Start);
            return new { pc.Id, zone.Rate, nextStart };
        });
        group.MapPost("/claim", ClaimMachine);
        group.MapPost("/release", async (Release input, Db db) =>
        {
            // Ignore a duplicate release, even after a new player has taken this seat.
            var pc = await db.Machines.SingleOrDefaultAsync(m => m.SessionId == input.SessionId);
            if (pc == null) return new { released = true };
            if (pc.Id != input.ComputerId) throw new ApiError(409, "Máy không khớp với phiên chơi.");
            pc.Release();
            await db.SaveChangesAsync();
            return new { released = true };
        });
    }

    private static async Task<IResult> ClaimMachine(Claim input, Db db)
    {
        var pc = await db.MachineById(input.ComputerId);
        if (pc.SessionId == input.SessionId)
            return Results.Ok(new { pc.Id, rate = pc.OccupiedRate, startedAt = pc.OccupiedAt });
        if (pc.Maintenance || pc.SessionId != null)
            throw new ApiError(409, "Máy đang bận hoặc bảo trì.");
        int rate = (await db.ZoneById(pc.Zone)).Rate;
        if (rate != input.ExpectedRate) throw new ApiError(409, "Giá giờ chơi đã thay đổi. Hãy thử lại.");
        var previous = await db.Machines.SingleOrDefaultAsync(m => m.SessionId == input.SessionId);
        if (previous?.Id != input.PreviousId) throw new ApiError(409, "Vị trí hiện tại của phiên đã thay đổi.");
        var now = DateTimeOffset.UtcNow;
        // A walk-in today must not consume a later reservation for the same member.
        var cutoff = now.AddMinutes(15);
        var reservation = await db.Upcoming(now).Where(b => b.ComputerId == pc.Id && b.Start <= cutoff)
            .OrderBy(b => b.Start).FirstOrDefaultAsync();
        if (reservation != null && reservation.MemberId != input.MemberId)
            throw new ApiError(409, "Máy đã được giữ cho khách khác.");

        // The filtered unique index prevents a session from owning two seats.
        // Free the old one before claiming the next, in one SQL transaction.
        await using var tx = await db.Database.BeginTransactionAsync();
        if (previous != null)
        {
            previous.Release();
            await db.SaveChangesAsync();
        }
        if (reservation != null) reservation.Status = "CheckedIn";
        pc.Assign(input.SessionId, rate, now);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return Results.Ok(new { pc.Id, rate, startedAt = now });
    }
}
