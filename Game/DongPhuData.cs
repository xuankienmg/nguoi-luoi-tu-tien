using System.Text.Json;
using VanDao.Data;

namespace VanDao.Game;

/// <summary>Động Phủ: Linh Khoáng (sinh linh thạch theo giờ, nâng cấp bằng linh thạch) + Dược Viên (trồng linh thảo theo thời gian).</summary>
public static class DongPhuData
{
    /// <summary>Mở Động Phủ từ Trúc Cơ (realm 1).</summary>
    public const int MinRealm = 1;

    // ---- Linh Khoáng ----
    public const int MineMaxLevel = 40;   // cân bằng 12/2026: gấp đôi (20 → 40)
    /// <summary>Kho khoáng chứa tối đa MineCapHours giờ sản lượng; đầy thì ngừng sinh.</summary>
    public const double MineCapHours = 12;
    /// <summary>Linh thạch mỗi giờ ở cấp L: 800·L^1.6 (cấp 1 ≈ 800/h, cấp 10 ≈ 32k/h, cấp 20 ≈ 97k/h, cấp 40 ≈ 293k/h).</summary>
    public static long MineRate(int level) => level <= 0 ? 0 : (long)Math.Round(800 * Math.Pow(level, 1.6));
    /// <summary>Giá nâng lên cấp L+1 = sản lượng/giờ cấp mới × (6 + 2L) giờ hoàn vốn.</summary>
    public static long MineUpgradeCost(int level) => MineRate(level + 1) * (6 + 2 * level);
    /// <summary>Cấp tối đa theo cảnh giới: Trúc Cơ 8, mỗi cảnh giới +4, tối đa 40 (cân bằng 12/2026: gấp đôi).</summary>
    public static int MineLevelCap(int realm) => Math.Clamp(4 + 4 * realm, 0, MineMaxLevel);
    public static long MineCap(int level) => (long)(MineRate(level) * MineCapHours);

    // ---- Dược Viên ----
    /// <summary>Luống i mở được từ cảnh giới PlotRealm[i] và tốn PlotUnlockCost[i] linh thạch (luống 1 mở sẵn).</summary>
    public static readonly int[] PlotRealm = [MinRealm, MinRealm, MinRealm, 3, 6];   // luống 4 Nguyên Anh, luống 5 Hợp Thể
    public static readonly long[] PlotUnlockCost = [0, 10_000, 50_000, 500_000, 3_000_000];
    public static int MaxPlots => PlotRealm.Length;
    /// <summary>Số luống cảnh giới cho phép mở.</summary>
    public static int Plots(int realm) => PlotRealm.Count(r => r <= realm);
    /// <summary>Số luống đã mở khóa (luống 1 luôn mở; luống đang có cây coi như đã mở).</summary>
    public static int UnlockedPlots(Save s)
    {
        var planted = s.Plots.FindLastIndex(x => x.Item.Length > 0) + 1;
        return Math.Clamp(Math.Max(Math.Max(s.PlotsUnlocked, 1), planted), 1, MaxPlots);
    }
    public const int HarvestQty = 3;
    /// <summary>Thời gian lớn theo phẩm linh thảo (phút).</summary>
    public static readonly Dictionary<string, int> GrowMinutes = new()
    {
        ["common"] = 30, ["uncommon"] = 60, ["rare"] = 120, ["epic"] = 240, ["legendary"] = 480, ["mythic"] = 720, ["divine"] = 1440,
    };
    /// <summary>Giá giống = giá bán × HarvestQty × SeedPriceMult (linh thạch).</summary>
    public const int SeedPriceMult = 4;

    /// <summary>Linh thảo trồng được: theo chương rơi thấp nhất ≤ cảnh giới hiện tại (bỏ Tẩy Tủy Thảo — rơi mọi chương).</summary>
    public static readonly (string Item, int Realm)[] Herbs = GameData.HerbDrops
        .Where(h => h.Item != "tay_tuy_thao" && h.Chapters.Length > 0)
        .GroupBy(h => h.Item).Select(g => (g.Key, g.Min(h => h.Chapters.Min())))
        .OrderBy(x => x.Item2).ThenBy(x => Array.IndexOf(GameData.RarityOrder, GameData.ItemById[x.Key].Rarity)).ToArray();

    public static bool CanPlant(string item, int realm) => Herbs.Any(h => h.Item == item && h.Realm <= realm);
    public static int GrowSeconds(string item) => GrowMinutes.GetValueOrDefault(GameData.ItemById[item].Rarity, 60) * 60;
    public static long SeedCost(string item) => (long)GameData.RarityPrice.GetValueOrDefault(GameData.ItemById[item].Rarity, 3) * HarvestQty * SeedPriceMult;

    public class Plot { public string Item { get; set; } = ""; public long PlantedAt { get; set; } }
    public class Save
    {
        public int MineLevel { get; set; }
        /// <summary>Mốc (unix giây) đã tính sản lượng khoáng tới; Stored = linh thạch đang nằm trong kho khoáng.</summary>
        public long MineAt { get; set; }
        public long Stored { get; set; }
        /// <summary>Số luống Dược Viên đã mở khóa (0 = chỉ luống 1).</summary>
        public int PlotsUnlocked { get; set; }
        public List<Plot> Plots { get; set; } = [];
    }

    public static Save Load(Player p)
    {
        if (string.IsNullOrWhiteSpace(p.DongPhuState)) return new();
        try { return JsonSerializer.Deserialize<Save>(p.DongPhuState) ?? new(); }
        catch (JsonException) { return new(); }
    }
    public static void Store(Player p, Save s) => p.DongPhuState = JsonSerializer.Serialize(s);

    /// <summary>Cộng sản lượng khoáng từ MineAt tới now vào kho (chặn ở MineCap).</summary>
    public static void Accrue(Save s, long now)
    {
        if (s.MineLevel <= 0) { s.MineAt = now; return; }
        if (s.MineAt <= 0 || s.MineAt > now) { s.MineAt = now; return; }
        var gained = (long)(MineRate(s.MineLevel) * (now - s.MineAt) / 3600.0);
        if (gained <= 0) return;   // chưa đủ 1 linh thạch: giữ mốc để không mất phần lẻ
        s.Stored = Math.Min(MineCap(s.MineLevel), s.Stored + gained);
        s.MineAt += (long)Math.Ceiling(gained * 3600.0 / MineRate(s.MineLevel));
        if (s.MineAt > now) s.MineAt = now;
    }
}
