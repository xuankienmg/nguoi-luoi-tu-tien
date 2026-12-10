using Microsoft.EntityFrameworkCore;
using VanDao.Data;
using VanDao.Game;

namespace GemSystemTests;

/// <summary>12/2026: Thiên Giới Ngọc Linh Hạch rơi mỗi lần hạ Boss Thiên Giới tầng ≥ ThaiAtCoreFloor, kể cả đánh lại (bước 4 kế hoạch Thái Ất).</summary>
public class ThaiAtCoreDropTests : IDisposable
{
    private readonly GameDbContext db = new(new DbContextOptionsBuilder<GameDbContext>().UseSqlite("Data Source=:memory:").Options);
    public void Dispose() => db.Dispose();

    private async Task<(GameService Game, Player P)> Setup(int unlockedFloor)
    {
        db.Database.OpenConnection();
        db.Database.EnsureCreated();
        var game = new GameService(db);
        var p = await game.CreateAsync("Thái Ất hạch");
        game.ChooseStarter(p, "hoa", PetData.StarterEgg);
        p.Realm = GameData.ThaiAtRealm; p.Stage = 2;
        p.Cleared = string.Join(";", Enumerable.Range(0, 5).SelectMany(d => Enumerable.Range(0, 10).Select(c => $"{d}.{c}")));
        foreach (var b in GameData.GearBases.Where(b => b.MinRealm == GameData.ThaiAtRealm))
        {
            var id = GameData.GearId(b, GameData.RarityOrder.Length - 1);
            p.Add(id, 1); game.Equip(p, id);
        }
        game.SelectDiff(p, EndlessData.Diff);
        p.DiffProg = $"5.0={unlockedFloor}";
        return (game, p);
    }

    [Fact]
    public void CoreFloorRule()
    {
        Assert.Equal(30, EndlessData.ThaiAtCoreFloor);
        Assert.True(EndlessData.DropsThaiAtCore(30));
        Assert.True(EndlessData.DropsThaiAtCore(300));
        Assert.False(EndlessData.DropsThaiAtCore(20));   // Boss dưới tầng 30
        Assert.False(EndlessData.DropsThaiAtCore(35));   // không phải tầng Boss
    }

    /// <summary>Phần thưởng sau mỗi trận thắng Thiên Giới (GameService.Tick gọi GrantThaiAtCore). Không chạy trận thật vì
    /// nhân vật thử chỉ có trang bị (không kỹ năng / linh thú / tinh thạch) không qua được Boss tầng 30.</summary>
    [Theory]
    [InlineData(30, 1)]
    [InlineData(300, 1)]
    [InlineData(20, 0)]
    [InlineData(35, 0)]
    public void EachBossWinFromFloor30GrantsOneCore(int floor, int expected)
    {
        var p = new Player();
        var loot = new Dictionary<string, int>();
        for (var i = 0; i < 3; i++) Assert.Equal(0, GameService.GrantThaiAtCore(p, floor, loot));   // đánh lại 3 lần
        Assert.Equal(3 * expected, p.Count(GameData.ThaiAtCore));
        Assert.Equal(3 * expected, loot.GetValueOrDefault(GameData.ThaiAtCore));
    }

    [Fact]
    public async Task BossFloorPreviewListsCore()
    {
        var (game, p) = await Setup(23);
        var e = (await game.BuildStateAsync(p)).Map.Endless!;
        Assert.Contains(e.Preview.Single(a => a.Index == 30).Drops!, d => d.Item == GameData.ThaiAtCore && d.Chance == 1);
        Assert.DoesNotContain(e.Preview.Single(a => a.Index == 20 || a.Index == 23).Drops!, d => d.Item == GameData.ThaiAtCore);
    }

    [Fact]
    public async Task MissingCoreMessagePointsToThienGioi()
    {
        var (game, p) = await Setup(1);
        p.Realm = GameData.KimTienRealm; p.Stage = 2; p.Qi = GameData.Realms[p.Realm].QiReq(2);
        var ex = Assert.Throws<GameException>(() => game.Advance(p));
        Assert.Contains("Thiên Giới", ex.Message);
    }
}
