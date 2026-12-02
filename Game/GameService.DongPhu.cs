using VanDao.Data;
using static VanDao.Game.DongPhuData;

namespace VanDao.Game;

/// <summary>Động Phủ: Linh Khoáng (thu / nâng cấp) và Dược Viên (gieo / thu hoạch linh thảo).</summary>
public partial class GameService
{
    public static bool DongPhuUnlocked(Player p) => p.Realm >= MinRealm;
    private static long DpNow(DateTimeOffset? now) => (now ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds();
    private static void DpGuard(Player p)
    {
        if (!DongPhuUnlocked(p)) throw new GameException($"Đạt {GameData.Realms[MinRealm].Name} để mở Động Phủ.");
    }

    /// <summary>Nâng Linh Khoáng lên 1 cấp (cấp 0 → 1 là khai mở mỏ). Thu kho trước khi nâng để không mất sản lượng.</summary>
    public (string msg, string kind) DongPhuMineUpgrade(Player p, DateTimeOffset? now = null)
    {
        DpGuard(p);
        var t = DpNow(now); var s = Load(p);
        Accrue(s, t);
        var cap = MineLevelCap(p.Realm);
        if (s.MineLevel >= MineMaxLevel) throw new GameException("Linh Khoáng đã đạt cấp tối đa.");
        if (s.MineLevel >= cap) throw new GameException($"Linh Khoáng cấp {s.MineLevel} đã chạm giới hạn cảnh giới; đột phá để nâng tiếp.");
        var cost = MineUpgradeCost(s.MineLevel);
        if (p.Count("linh_thach") < cost) throw new GameException($"Cần {cost:N0} linh thạch để nâng Linh Khoáng.");
        var collected = DpCollect(p, s);
        p.Add("linh_thach", -cost);
        s.MineLevel++; s.MineAt = t;
        Store(p, s);
        var head = s.MineLevel == 1 ? "Khai mở Linh Khoáng" : $"Linh Khoáng lên cấp {s.MineLevel}";
        return Log(p, $"{head}: {MineRate(s.MineLevel):N0} linh thạch/giờ (tốn {cost:N0}).{(collected > 0 ? $" Thu kho +{collected:N0}." : "")}", "good");
    }

    /// <summary>Thu linh thạch trong kho Linh Khoáng.</summary>
    public (string msg, string kind) DongPhuMineCollect(Player p, DateTimeOffset? now = null)
    {
        DpGuard(p);
        var s = Load(p);
        if (s.MineLevel <= 0) throw new GameException("Chưa khai mở Linh Khoáng.");
        Accrue(s, DpNow(now));
        var got = DpCollect(p, s);
        Store(p, s);
        if (got <= 0) throw new GameException("Kho khoáng còn trống, chờ thêm chút nữa.");
        return Log(p, $"Thu Linh Khoáng: +{got:N0} linh thạch.", "good");
    }
    private static long DpCollect(Player p, Save s)
    {
        var got = s.Stored; if (got <= 0) return 0;
        p.Add("linh_thach", got); s.Stored = 0;
        return got;
    }

    /// <summary>Gieo linh thảo vào luống trống: tốn giống (linh thạch), lớn sau GrowSeconds.</summary>
    public (string msg, string kind) DongPhuPlant(Player p, int plot, string item, DateTimeOffset? now = null)
    {
        DpGuard(p);
        var s = Load(p); var n = Plots(p.Realm);
        if (plot < 0 || plot >= n) throw new GameException("Luống không hợp lệ.");
        if (plot >= UnlockedPlots(s)) throw new GameException("Luống này chưa mở khóa.");
        if (!GameData.ItemById.ContainsKey(item) || !CanPlant(item, p.Realm)) throw new GameException("Chưa trồng được loại linh thảo này.");
        while (s.Plots.Count < n) s.Plots.Add(new());
        if (s.Plots[plot].Item.Length > 0) throw new GameException("Luống này đang có cây.");
        var cost = SeedCost(item);
        if (p.Count("linh_thach") < cost) throw new GameException($"Cần {cost:N0} linh thạch mua giống.");
        p.Add("linh_thach", -cost);
        s.Plots[plot] = new() { Item = item, PlantedAt = DpNow(now) };
        Store(p, s);
        return Log(p, $"Gieo {GameData.ItemById[item].Name} ở luống {plot + 1} (tốn {cost:N0} linh thạch).", "good");
    }

    /// <summary>Mở khóa luống kế tiếp của Dược Viên bằng linh thạch (phải mở theo thứ tự, cần đủ cảnh giới).</summary>
    public (string msg, string kind) DongPhuUnlockPlot(Player p)
    {
        DpGuard(p);
        var s = Load(p); var i = UnlockedPlots(s);
        if (i >= MaxPlots) throw new GameException("Dược Viên đã mở hết luống.");
        if (p.Realm < PlotRealm[i]) throw new GameException($"Đạt {GameData.Realms[PlotRealm[i]].Name} để mở luống {i + 1}.");
        var cost = PlotUnlockCost[i];
        if (p.Count("linh_thach") < cost) throw new GameException($"Cần {cost:N0} linh thạch để mở luống {i + 1}.");
        p.Add("linh_thach", -cost);
        s.PlotsUnlocked = i + 1;
        Store(p, s);
        return Log(p, $"Mở khóa luống {i + 1} Dược Viên (tốn {cost:N0} linh thạch).", "good");
    }

    /// <summary>Thu hoạch mọi luống đã chín (plot = -1) hoặc một luống.</summary>
    public (string msg, string kind) DongPhuHarvest(Player p, int plot = -1, DateTimeOffset? now = null)
    {
        DpGuard(p);
        var s = Load(p); var t = DpNow(now);
        var ready = s.Plots.Select((x, i) => (x, i))
            .Where(z => z.x.Item.Length > 0 && GameData.ItemById.ContainsKey(z.x.Item) && t - z.x.PlantedAt >= GrowSeconds(z.x.Item) && (plot < 0 || z.i == plot)).ToList();
        if (ready.Count == 0) throw new GameException("Chưa có luống nào chín.");
        var newKinds = ready.Select(z => z.x.Item).Distinct().Count(id => p.Count(id) == 0);
        if (BagCap(p) - BagUsed(p) < newKinds) throw new GameException("Hành trang đầy, không thu hoạch được.");
        var got = new Dictionary<string, int>();
        foreach (var (x, _) in ready) { got[x.Item] = got.GetValueOrDefault(x.Item) + HarvestQty; x.Item = ""; x.PlantedAt = 0; }
        foreach (var (id, q) in got) p.Add(id, q);
        Store(p, s);
        return Log(p, $"Thu hoạch Dược Viên: {string.Join(", ", got.Select(g => $"{GameData.ItemById[g.Key].Name} ×{g.Value}"))}.", "good");
    }

    public DongPhuDto? DongPhuStateFor(Player p, DateTimeOffset? now = null)
    {
        if (!DongPhuUnlocked(p)) return null;
        var t = DpNow(now); var s = Load(p);
        Accrue(s, t);   // chỉ tính để hiển thị, không lưu
        var open = UnlockedPlots(s);
        var plots = Enumerable.Range(0, MaxPlots).Select(i =>
        {
            if (i >= open) return new DongPhuPlotDto(i, null, 0, 0, true, PlotUnlockCost[i], PlotRealm[i], GameData.Realms[PlotRealm[i]].Name);
            var x = i < s.Plots.Count ? s.Plots[i] : null;
            if (x is null || x.Item.Length == 0 || !GameData.ItemById.ContainsKey(x.Item)) return new DongPhuPlotDto(i, null, 0, 0);
            return new DongPhuPlotDto(i, x.Item, x.PlantedAt * 1000, (x.PlantedAt + GrowSeconds(x.Item)) * 1000);
        }).ToList();
        var seeds = Herbs.Where(h => h.Realm <= p.Realm).Select(h => new DongPhuSeedDto(h.Item, SeedCost(h.Item), GrowSeconds(h.Item), HarvestQty)).ToList();
        var lv = s.MineLevel;
        return new DongPhuDto(lv, MineLevelCap(p.Realm), MineMaxLevel, MineRate(lv), MineRate(lv + 1), s.Stored, MineCap(lv),
            lv < MineMaxLevel ? MineUpgradeCost(lv) : 0, t * 1000, plots, seeds);
    }
}
