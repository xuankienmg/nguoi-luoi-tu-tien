using VanDao.Game;

namespace GemSystemTests;

/// <summary>12/2026: chỉ số trang bị Atk/Hp/Def dùng long (bộ Thái Ất vượt int.MaxValue), không đổi cân bằng.</summary>
public class GearStatLongTests
{
    [Fact]
    public void ItemStatsAreLong()
    {
        Assert.Equal(typeof(long), typeof(ItemDef).GetProperty(nameof(ItemDef.Atk))!.PropertyType);
        Assert.Equal(typeof(long), typeof(ItemDef).GetProperty(nameof(ItemDef.Hp))!.PropertyType);
        Assert.Equal(typeof(long), typeof(ItemDef).GetProperty(nameof(ItemDef.Def))!.PropertyType);
    }

    [Fact]
    public void ItemStatsHoldValuesAboveInt()
    {
        var hp = (long)int.MaxValue * 3;
        var it = GameData.GearBases[0] with { Hp = hp };
        Assert.Equal(hp, it.Hp);
    }

    [Fact]
    public void EveryGearVariantHasNonNegativeStats()
    {
        // Tràn số làm chỉ số âm; mọi món × mọi phẩm phải >= 0.
        foreach (var b in GameData.GearBases)
            for (var q = 0; q < GameData.RarityOrder.Length; q++)
            {
                if (!GameData.ItemById.TryGetValue(GameData.GearId(b, q), out var it)) continue;
                Assert.True(it.Atk >= 0 && it.Hp >= 0 && it.Def >= 0, it.Id);
            }
    }
}
