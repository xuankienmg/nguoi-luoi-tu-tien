using VanDao.Game;

namespace GemSystemTests;

/// <summary>12/2026: phẩm 12 "Thái Ất" cho trang bị và Thần Phẩm luyện đan (bước 2 kế hoạch cảnh giới Thái Ất).</summary>
public class ThaiAtGradeTests
{
    [Fact]
    public void TwelveGradesAreDefinedConsistentlyForGearAndAlchemy()
    {
        // Mọi bảng theo phẩm phải cùng dài 12 (thiếu một bảng làm GameData không khởi tạo được).
        Assert.Equal(12, GameData.RarityOrder.Length);
        Assert.Equal(12, GameData.QualityName.Length);
        Assert.Equal(12, GameData.QualityColor.Length);
        Assert.Equal(12, GameData.QualityMult.Length);
        Assert.Equal(12, GameData.HapLinh.Length);
        Assert.Equal(12, EquipmentEffects.QualityScale.Length);
        Assert.Equal(11, GameData.FuseChance.Length);          // Luyện khí: 11 bước Phàm → Thái Ất
        Assert.Equal(12, EquipmentBudget.Basic.Length);
        Assert.Equal(12, EquipmentBudget.Utility.Length);
        Assert.Equal("thaiat", GameData.RarityOrder[^1]);
        Assert.Equal("Thái Ất", GameData.QualityName[^1]);
        Assert.Equal("#A493FF", GameData.QualityColor[^1]);
        Assert.Equal(.05, GameData.FuseChance[^1]);
        Assert.True(GameData.RarityPrice.ContainsKey("thaiat"));
    }

    [Fact]
    public void EveryGearHasAStrongerThaiAtVariant()
    {
        foreach (var b in GameData.GearBases)
        {
            var hi = GameData.ItemById[GameData.GearId(b, 11)];
            var lo = GameData.ItemById[GameData.GearId(b, 10)];
            Assert.Equal("thaiat", hi.Rarity);
            Assert.True(hi.Atk + hi.Hp + hi.Def > lo.Atk + lo.Hp + lo.Def, hi.Id);
            Assert.True(GameData.SellPrice(hi) > GameData.SellPrice(lo), hi.Id);
        }
    }

    [Fact]
    public void AlchemyHasDivineRank12()
    {
        Assert.Equal(12, Alchemy.MaxRank);
        Assert.Equal("Thần Phẩm - Luyện Đan Thần Tôn", Alchemy.RankName(12));
        Assert.Equal("Thánh Phẩm - Luyện Đan Thánh Sư", Alchemy.RankName(11));
        Assert.Equal(12, Alchemy.RankOf(Alchemy.ExpAt(12)));
        Assert.Equal(11, Alchemy.RankOf(Alchemy.ExpAt(12) - 1));
        Assert.Equal(21_039_700, Alchemy.ExpAt(12));
        Assert.Equal(708_588, Alchemy.ExpPerPill(12));
    }
}
