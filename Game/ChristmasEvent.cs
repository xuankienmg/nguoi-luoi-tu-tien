namespace VanDao.Game;

public static class ChristmasEvent
{
    public const string Envelope = "li_xi_giang_sinh";
    private static readonly TimeSpan Vietnam = TimeSpan.FromHours(7);
    public static readonly DateTimeOffset StartsAt = new(2026, 12, 9, 0, 0, 0, Vietnam);
    public static readonly DateTimeOffset EndsAt = new(2026, 12, 27, 0, 0, 0, Vietnam);

    internal static readonly DailyQuestData.Chest[] Milestones =
    [
        DailyQuestData.DailyChests[0] with { Points = 3 },
        DailyQuestData.DailyChests[2] with
        {
            Points = 8,
            Items = [new(ForgeData.Rewind, 1), .. DailyQuestData.DailyChests[2].Items]
        },
        DailyQuestData.DailyChests[4] with
        {
            Points = 10,
            Items = [new("thu_dan_thuong_co", 1), new("gem_linh_lv9", 1), .. DailyQuestData.DailyChests[4].Items]
        }
    ];

    public static bool ActiveAt(DateTimeOffset? at) => at >= StartsAt && at < EndsAt;

    internal static List<DailyQuestData.Reward> RewardsFor(DailyQuestData.Chest milestone, int realm) =>
        DailyQuestData.RewardsFor(milestone, realm)
            .Select(r => r.Item == "linh_thach" ? new DailyQuestData.Reward(Envelope, 1) : r).ToList();
}
