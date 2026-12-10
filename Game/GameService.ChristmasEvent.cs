using VanDao.Data;

namespace VanDao.Game;

public partial class GameService
{
    private (string, string, CraftResultDto) OpenChristmasGemChest(Player p, string chest, int level, string? choice)
    {
        if (p.Count(chest) < 1) throw new GameException("Hành trang đã hết rương này.");
        if (choice is null || GemData.GemLevel(choice) != level - 1)
            throw new GameException($"Hãy chọn một Tinh Thạch cấp {level}.");
        if (p.Count(choice) == 0 && p.Count(chest) > 1 && BagUsed(p) >= BagCap(p))
            throw new GameException("Hành trang cần một ô trống để mở rương.");

        p.Add(chest, -1);
        p.Add(choice, 1);
        var (message, kind) = Log(p, $"Mở rương: nhận {GameData.ItemById[choice].Name}.", "gold");
        return (message, kind, new CraftResultDto("chest:tinh_thach", new(choice, 1), [new(chest, 1)]));
    }

    public static ChristmasDto ChristmasStateAt(Player p, DateTimeOffset? at)
    {
        var milestones = ChristmasEvent.Milestones.Select((m, i) => new DailyQuestChestDto(
            m.Points, (p.Christmas2026DailyClaimed & (1 << i)) != 0,
            ChristmasEvent.RewardsFor(m, p.Realm).Select(r => new ItemQtyDto(r.Item, r.Qty)).ToList())).ToList();
        return new(ChristmasEvent.ActiveAt(at), ChristmasEvent.EndsAt.ToUnixTimeMilliseconds(),
            p.Christmas2026DailyEarned, p.Christmas2026DailyHung, EventBlocked(p), milestones, Player.AdminEnabled);
    }

    private static void RequireChristmas(Player p, DateTimeOffset? at)
    {
        if (at is null) throw new GameException("Cần kết nối mạng để tham gia sự kiện Giáng Sinh.");
        if (!ChristmasEvent.ActiveAt(at)) throw new GameException("Sự kiện Giáng Sinh chưa mở hoặc đã kết thúc.");
        if (EventBlocked(p) is { } why) throw new GameException(why);
    }

    public (string, string) HangChristmas(Player p) => HangChristmasAt(p, EventNow);

    public (string, string) HangChristmasAt(Player p, DateTimeOffset? at)
    {
        RequireChristmas(p, at);
        var count = p.Christmas2026DailyEarned - p.Christmas2026DailyHung;
        if (count <= 0) throw new GameException("Chưa có quả châu để treo.");
        p.Christmas2026DailyHung = p.Christmas2026DailyEarned;
        return Log(p, $"Đã treo {count} quả châu lên cây thông Tiên Môn.", "gold");
    }

    public (string, string) ClaimChristmas(Player p, int index) => ClaimChristmasAt(p, index, EventNow);

    public (string, string) ClaimChristmasAt(Player p, int index, DateTimeOffset? at)
    {
        if (!Player.AdminEnabled) RequireChristmas(p, at);
        if (index < 0 || index >= ChristmasEvent.Milestones.Length) throw new GameException("Mốc quà Giáng Sinh không hợp lệ.");
        var milestone = ChristmasEvent.Milestones[index];
        var bit = 1 << index;
        if ((p.Christmas2026DailyClaimed & bit) != 0) throw new GameException("Đã nhận quà Giáng Sinh ở mốc này.");
        if (!Player.AdminEnabled && p.Christmas2026DailyHung < milestone.Points) throw new GameException($"Cần treo {milestone.Points} quả châu để nhận quà.");
        var rewards = ChristmasEvent.RewardsFor(milestone, p.Realm);
        var slots = rewards.Select(r => r.Item).Distinct().Count(id => !IsCurrency(id) && p.Count(id) == 0);
        if (BagCap(p) - BagUsed(p) < slots) throw new GameException($"Hành trang cần {slots} ô trống để nhận quà.");
        foreach (var reward in rewards) p.Add(reward.Item, reward.Qty);
        p.Christmas2026DailyClaimed |= bit;
        return Log(p, $"Đã nhận quà Giáng Sinh mốc {milestone.Points} quả châu.", "gold");
    }
}
