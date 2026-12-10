using VanDao.Game;

namespace GemSystemTests;

/// <summary>Linh thú lên Thái Ất Chân Tiên (12/2026): trần cấp 1089, chỉ số ×5, đột phá cần Thiên Giới Ngọc Linh Hạch.</summary>
public class ThaiAtPetTests
{
    [Fact]
    public void PetMaxRealmIsThaiAt()
    {
        Assert.Equal(GameData.ThaiAtRealm, PetData.MaxRealm);
        Assert.Equal(GameData.Realms.Count, PetData.RealmStatScale.Length);
        Assert.Equal(PetData.RealmStatScale[GameData.KimTienRealm] * 5, PetData.RealmStatScale[GameData.ThaiAtRealm]);
    }

    [Fact]
    public void ThaiAtLevelCapIs1089AndExpStaysFinite()
    {
        Assert.Equal(1089, PetData.LevelCap(GameData.ThaiAtRealm));
        Assert.Equal(1089, PetData.AdminLevelCap);
        for (var lv = 999; lv < 1089; lv++) Assert.InRange(PetData.ExpNeed(lv), PetData.ExpNeed(lv - 1), int.MaxValue);
    }

    [Fact]
    public void BreakToThaiAtNeedsThienGioiCore()
    {
        Assert.Equal(GameData.ThaiAtCore, PetData.BreakCore(GameData.ThaiAtRealm));
        var cost = PetData.BreakCost(GameData.ThaiAtRealm);
        Assert.Equal(4, cost[GameData.ThaiAtCore]);
        Assert.Equal(GameData.Realms[GameData.KimTienRealm].BreakCost!["linh_thach"] * 5, cost["linh_thach"]);
        Assert.Equal(GameData.Realms[GameData.KimTienRealm].BreakChance, PetData.BreakChance(GameData.ThaiAtRealm));
    }
}
