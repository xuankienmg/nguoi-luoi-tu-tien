using Microsoft.EntityFrameworkCore;
using VanDao.Data;
using VanDao.Game;

namespace GemSystemTests;

/// <summary>Động Phủ: mở từ Trúc Cơ, Linh Khoáng sinh linh thạch theo giờ (chặn kho), nâng cấp bằng linh thạch; Dược Viên gieo → chín → thu hoạch.</summary>
public class DongPhuTests : IDisposable
{
    private readonly GameDbContext db = new(new DbContextOptionsBuilder<GameDbContext>().UseSqlite("Data Source=:memory:").Options);
    public void Dispose() => db.Dispose();
    private static readonly DateTimeOffset T0 = new(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);

    private async Task<(GameService Game, Player P)> Setup(int realm = 1)
    {
        db.Database.OpenConnection(); db.Database.EnsureCreated();
        var game = new GameService(db);
        var p = await game.CreateAsync("DP");
        game.ChooseStarter(p, "hoa", PetData.StarterEgg);
        p.Realm = realm;
        p.Add("linh_thach", 10_000_000);
        return (game, p);
    }

    [Fact]
    public async Task LockedBeforeTrucCo()
    {
        var (game, p) = await Setup(realm: 0);
        Assert.Null(game.DongPhuStateFor(p));
        Assert.Throws<GameException>(() => game.DongPhuMineUpgrade(p, T0));
    }

    [Fact]
    public async Task MineProducesPerHourAndCaps()
    {
        var (game, p) = await Setup();
        var stones = p.Count("linh_thach");
        game.DongPhuMineUpgrade(p, T0);
        Assert.Equal(stones - DongPhuData.MineUpgradeCost(0), p.Count("linh_thach"));
        var rate = DongPhuData.MineRate(1);
        Assert.Equal(rate * 2, game.DongPhuStateFor(p, T0.AddHours(2))!.Stored);
        var before = p.Count("linh_thach");
        game.DongPhuMineCollect(p, T0.AddHours(2));
        Assert.Equal(before + rate * 2, p.Count("linh_thach"));
        Assert.Throws<GameException>(() => game.DongPhuMineCollect(p, T0.AddHours(2)));
        Assert.Equal(DongPhuData.MineCap(1), game.DongPhuStateFor(p, T0.AddDays(5))!.Stored);   // chặn ở 12 giờ
    }

    [Fact]
    public async Task UpgradeCollectsFirstAndRespectsRealmCap()
    {
        var (game, p) = await Setup();
        game.DongPhuMineUpgrade(p, T0);
        var before = p.Count("linh_thach");
        game.DongPhuMineUpgrade(p, T0.AddHours(1));   // thu 1 giờ cấp 1 rồi trừ phí cấp 2
        Assert.Equal(before + DongPhuData.MineRate(1) - DongPhuData.MineUpgradeCost(1), p.Count("linh_thach"));
        for (var i = 2; i < DongPhuData.MineLevelCap(1); i++) game.DongPhuMineUpgrade(p, T0.AddHours(1));
        Assert.Equal(DongPhuData.MineLevelCap(1), game.DongPhuStateFor(p, T0.AddHours(1))!.MineLevel);
        Assert.Throws<GameException>(() => game.DongPhuMineUpgrade(p, T0.AddHours(1)));
    }

    [Fact]
    public async Task GardenPlantGrowHarvest()
    {
        var (game, p) = await Setup();
        var st = game.DongPhuStateFor(p, T0)!;
        Assert.Equal(DongPhuData.MaxPlots, st.Plots.Count);
        Assert.Single(st.Plots, x => !x.Locked);   // chỉ luống 1 mở sẵn
        Assert.DoesNotContain(st.Seeds, s => s.Item == "thien_nien_sam");   // linh thảo Nguyên Anh chưa trồng được
        Assert.Throws<GameException>(() => game.DongPhuPlant(p, 0, "thien_nien_sam", T0));
        var herb = "tu_linh_thao"; var have = p.Count(herb);
        game.DongPhuPlant(p, 0, herb, T0);
        Assert.Throws<GameException>(() => game.DongPhuPlant(p, 0, herb, T0));
        Assert.Throws<GameException>(() => game.DongPhuHarvest(p, -1, T0.AddMinutes(10)));
        game.DongPhuHarvest(p, -1, T0.AddSeconds(DongPhuData.GrowSeconds(herb)));
        Assert.Equal(have + DongPhuData.HarvestQty, p.Count(herb));
        Assert.Null(game.DongPhuStateFor(p, T0)!.Plots[0].Item);
    }

    [Fact]
    public async Task PlotsUnlockInOrderWithStonesAndRealm()
    {
        var (game, p) = await Setup();
        Assert.Throws<GameException>(() => game.DongPhuPlant(p, 1, "tu_linh_thao", T0));   // luống 2 chưa mở
        var before = p.Count("linh_thach");
        game.DongPhuUnlockPlot(p);
        game.DongPhuUnlockPlot(p);
        Assert.Equal(before - DongPhuData.PlotUnlockCost[1] - DongPhuData.PlotUnlockCost[2], p.Count("linh_thach"));
        game.DongPhuPlant(p, 2, "tu_linh_thao", T0);
        Assert.Throws<GameException>(() => game.DongPhuUnlockPlot(p));   // luống 4 cần Nguyên Anh
        p.Realm = 3;
        game.DongPhuUnlockPlot(p);
        var st = game.DongPhuStateFor(p, T0)!;
        Assert.Equal(4, st.Plots.Count(x => !x.Locked));
        Assert.Equal(6, st.Plots[4].NeedRealm);
    }

    [Fact]
    public void MineLevelCapDoubled()
    {
        Assert.Equal(40, DongPhuData.MineMaxLevel);
        Assert.Equal(8, DongPhuData.MineLevelCap(1));
        Assert.Equal(40, DongPhuData.MineLevelCap(20));
    }
}
