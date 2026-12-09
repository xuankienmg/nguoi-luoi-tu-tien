namespace VanDao.Game;

public static class ChristmasEvent
{
    public const string Envelope = "li_xi_giang_sinh";
    public const string GemChest9 = "ruong_tinh_thach_9", GemChest10 = "ruong_tinh_thach_10";

    public static int GemChestLevel(string id) => id switch
    {
        GemChest9 => 9,
        GemChest10 => 10,
        _ => 0
    };
    private static readonly TimeSpan Vietnam = TimeSpan.FromHours(7);
    public static readonly DateTimeOffset StartsAt = new(2026, 12, 9, 0, 0, 0, Vietnam);
    public static readonly DateTimeOffset EndsAt = new(2026, 12, 27, 0, 0, 0, Vietnam);

    internal static readonly DailyQuestData.Chest[] Milestones =
    [
        DailyQuestData.DailyChests[0] with { Points = 3, Items = [new(Envelope, 2), .. DailyQuestData.DailyChests[0].Items] },
        DailyQuestData.DailyChests[2] with
        {
            Points = 5,
            Items = [new(Envelope, 3), new(ForgeData.Rewind, 3), new("thu_dan_thuong_co", 1), new(GemChest9, 1), .. DailyQuestData.DailyChests[2].Items]
        },
        DailyQuestData.DailyChests[4] with
        {
            Points = 10,
            Items = [new(Envelope, 5), new("thu_dan_thuong_co", 3), new(GemChest10, 3),
                new("thuong_pham_linh_thach", 20), .. DailyQuestData.DailyChests[4].Items.Where(r => r.Item != "thuong_pham_linh_thach")]
        }
    ];

    public static bool ActiveAt(DateTimeOffset? at) => at >= StartsAt && at < EndsAt;

    internal static List<DailyQuestData.Reward> RewardsFor(DailyQuestData.Chest milestone, int realm) =>
        DailyQuestData.RewardsFor(milestone, realm)
            .Where(r => r.Item != "linh_thach").ToList();
}
