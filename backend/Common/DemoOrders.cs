namespace Hub36.Common;

// The two independent databases start with matching order and invoice fixtures.
public record DemoOrder(int Id, int MemberId, string ComputerId, string Product, int Price, int MinutesAgo);
public static class DemoOrders
{
    public static IReadOnlyList<DemoOrder> All { get; } =
    [
        new(1, 4, "PC-01", "Mì trứng", 25000, 2),
        new(2, 5, "VIP-01", "Combo mì + nước", 35000, 5)
    ];
}
