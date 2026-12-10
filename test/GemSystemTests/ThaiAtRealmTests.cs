using Microsoft.EntityFrameworkCore;
using VanDao.Data;
using VanDao.Game;

namespace GemSystemTests;

/// <summary>Thái Ất Chân Tiên (12/2026): cảnh giới thứ 12 sau Kim Tiên (bước 3 docs/plans/canh-gioi-12-thai-at.md).</summary>
public class ThaiAtRealmTests : IDisposable
{
    private const int Ta = GameData.ThaiAtRealm, Kt = GameData.KimTienRealm;
    private sealed class Roll(double value) : Random { public override double NextDouble() => value; }
    private readonly GameDbContext db = new(new DbContextOptionsBuilder<GameDbContext>().UseSqlite("Data Source=:memory:").Options);
    public ThaiAtRealmTests() { db.Database.OpenConnection(); db.Database.EnsureCreated(); }
    public void Dispose() => db.Dispose();

    private async Task<(GameService game, Player p)> At(int realm, int stage)
    {
        var game = new GameService(db);
        var p = await game.CreateAsync("Thai At Test");
        game.ChooseStarter(p, "hoa", PetData.StarterEgg);
        p.Realm = realm; p.Stage = stage;
        p.Qi = GameData.Realms[realm].QiReq(stage);
        return (game, p);
    }

    [Fact]
    public void RealmFollowsKimTienWithThienGioiCoreGate()
    {
        Assert.Equal(Ta + 1, GameData.Realms.Count);
        var kimTien = GameData.Realms[Kt];
        var thaiAt = GameData.Realms[Ta];
        Assert.Equal("Thái Ất Chân Tiên", thaiAt.Name);
        Assert.Equal(3, thaiAt.Stages.Length);
        Assert.Equal(1000, thaiAt.BagSlots);
        Assert.Null(thaiAt.BreakCost);
        Assert.Equal(5 * kimTien.StatMult, thaiAt.StatMult);
        Assert.Equal(16 * kimTien.QiReq(0), thaiAt.QiReq(0));
        Assert.Equal(.05, kimTien.BreakChance);
        Assert.Equal(1, kimTien.BreakCost![GameData.ThaiAtPill]);
        Assert.Equal(1, kimTien.BreakCost[GameData.ThaiAtCore]);
        Assert.Equal(36_000_000, kimTien.BreakCost["linh_thach"]);
        Assert.Equal(GameData.ThaiAtCore, kimTien.BossItem);
        Assert.Contains(GameData.ThaiAtCore, thaiAt.Resources);
    }

    [Fact]
    public void PillsAndBreakPillsAreDefined()
    {
        var pill = GameData.ItemById[GameData.ThaiAtPill];
        Assert.Equal(12, pill.Tier);                                     // Thần Phẩm
        Assert.Equal("thaiat", GameData.ItemById[Alchemy.VariantId(GameData.ThaiAtPill, 0)].Rarity);
        Assert.Contains(GameData.Brews, b => b.Out == GameData.ThaiAtPill);
        Assert.Equal("Thái Ất Phá Chướng Đan", GameData.ItemById[GameData.BreakPillId(Kt)].Name);
        Assert.Equal("Thái Ất Phá Chướng Đan · Nội cảnh", GameData.ItemById[GameData.BreakPillId(Ta)].Name);
        Assert.Contains(GameData.Brews, b => b.Out == GameData.BreakPillId(Ta));
        Assert.Equal("boss", GameData.ItemById[GameData.ThaiAtCore].Type);
    }

    [Fact]
    public void GearSetHasTenPiecesStrongerThanKimTien()
    {
        var set = GameData.GearBases.Where(b => b.MinRealm == Ta).ToList();
        Assert.Equal(10, set.Count);
        Assert.All(set, b => Assert.StartsWith("ta_", b.Id));
        foreach (var b in set)
        {
            var kt = GameData.GearBases.Single(x => x.MinRealm == Kt && x.Slot == b.Slot);
            for (var q = 0; q < GameData.RarityOrder.Length; q++)
            {
                var hi = GameData.ItemById[GameData.GearId(b, q)];
                var lo = GameData.ItemById[GameData.GearId(kt, q)];
                Assert.True(hi.Atk >= 0 && hi.Hp >= 0 && hi.Def >= 0, hi.Id);   // không tràn số (long)
                Assert.True(hi.Atk + hi.Hp + hi.Def > lo.Atk + lo.Hp + lo.Def, hi.Id);
            }
        }
        // Máu Dây chuyền phẩm 12 vượt int: chặn tràn số B1
        Assert.Contains(set.Select(b => GameData.ItemById[GameData.GearId(b, 11)]), i => i.Hp > int.MaxValue);
        Assert.Equal(60, GameData.GearLevelOf(set[0]));
    }

    [Fact]
    public void SkillsAndBooksExtendToThaiAt()
    {
        foreach (var el in new[] { "hoa", "thuy", "moc", "tho", "loi", "bang", "gio" })
        {
            Assert.Contains(SkillData.Skills, s => s.Id == $"{el}_thai_at_active" && s.MinRealm == Ta);
            Assert.Contains(SkillData.Skills, s => s.Id == $"{el}_thai_at_passive" && s.MinRealm == Ta);
            Assert.Contains(SkillData.Skills, s => s.Element == el && s.MinRealm == Ta && s.Book != "");
        }
        Assert.Equal(49, PassiveBooks.Items.Length);
        var vip = GameService.VipOffersFor(new Player { Realm = Ta });
        Assert.Contains(vip, o => o.Item == "bd_thai_at_ngoc_diem_phan_thien");
    }

    [Fact]
    public async Task KimTienPeakBreaksThroughToThaiAtAndPaysTheCost()
    {
        var (game, p) = await At(Kt, GameData.Realms[Kt].Stages.Length - 1);
        var cost = GameData.Realms[Kt].BreakCost!;
        foreach (var (id, n) in cost) p.Add(id, n);
        var before = cost.ToDictionary(c => c.Key, c => p.Count(c.Key));
        var (_, kind) = game.Advance(p, new Roll(0));
        Assert.Equal("gold", kind);
        Assert.Equal(Ta, p.Realm); Assert.Equal(0, p.Stage);
        foreach (var (id, n) in cost) Assert.Equal(before[id] - n, p.Count(id));
    }

    [Fact]
    public async Task FailedThaiAtBreakthroughLosesCoreAndKeepsRealm()
    {
        var (game, p) = await At(Kt, GameData.Realms[Kt].Stages.Length - 1);
        foreach (var (id, n) in GameData.Realms[Kt].BreakCost!) p.Add(id, n);
        game.Advance(p, new Roll(0.99));
        Assert.Equal(Kt, p.Realm);
        Assert.Equal(0, p.Count(GameData.ThaiAtCore));
    }

    [Fact]
    public async Task ThaiAtStagesAdvanceThenTheFinalRealmRefusesFurtherBreak()
    {
        var (game, p) = await At(Ta, 0);
        for (var s = 0; s < GameData.Realms[Ta].Stages.Length - 1; s++)
        {
            p.Qi = GameData.Realms[Ta].QiReq(p.Stage);
            foreach (var (id, n) in GameData.Realms[Ta].StageCost(p.Stage)) p.Add(id, n);
            game.Advance(p, new Roll(0));
            Assert.Equal(s + 1, p.Stage);
        }
        p.Qi = GameData.Realms[Ta].QiReq(p.Stage);
        var ex = Assert.Throws<GameException>(() => game.Advance(p, new Roll(0)));
        Assert.Contains("cao nhất", ex.Message);
        Assert.Equal(Ta, p.Realm);
        var st = GameService.Stats(p);
        Assert.True(st.Atk > 0 && st.Hp > 0 && st.Def > 0);
        Assert.True(GameService.Power(p) > 0);
    }
}
