// Shared sample data only. Each service initializes its own database.
internal static class Demo
{
    public static readonly (string Zone, int Rate, string Prefix, int Count, string Spec)[] Zones =
    [
        ("Standard", 8000, "PC", 12, "Core i5-12400F · RTX 3060 · RAM 16 GB · 144 Hz"),
        ("VIP", 15000, "VIP", 6, "Core i7-13700F · RTX 4070 · RAM 32 GB · 240 Hz"),
        ("Gaming", 20000, "GM", 6, "Ryzen 7 7800X3D · RTX 4080 · RAM 32 GB · 360 Hz")
    ];

    public static readonly (int Id, int MemberId, string ComputerId, int Minutes)[] Playing =
    [
        (1, 4, "PC-01", 38),
        (2, 5, "VIP-01", 76)
    ];

    public static readonly (int MemberId, string ComputerId, int StartsInMinutes)[] Reserved =
    [
        (4, "PC-05", 60),
        (5, "VIP-02", 120)
    ];
}
