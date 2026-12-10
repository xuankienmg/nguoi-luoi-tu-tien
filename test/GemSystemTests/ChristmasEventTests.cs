using Microsoft.EntityFrameworkCore;
using VanDao.Data;
using VanDao.Game;

namespace GemSystemTests;

public class ChristmasEventTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 9, 0, 0, 0, TimeSpan.FromHours(7));

    [Fact]
    public void CompletingTasksAloneDoesNotEarnSnowflakes()
    {
        var player = new Player { NewbieQuestStep = NewbieQuestData.Total };
        void Kill(DateTimeOffset when, int count) =>
            GameService.RecordDailyAt(player, DailyQuestData.EvKill, count, when);

        Kill(Start.AddTicks(-1), 50);
        Kill(Start, 49);
        Assert.Equal(0, player.Christmas2026DailyEarned);
        Kill(Start, 1);
        Kill(Start, 50);
        Assert.Equal(0, player.Christmas2026DailyEarned);
        Kill(Start.AddDays(17), 50);
        Kill(Start.AddDays(18), 50);
        Assert.Equal(0, player.Christmas2026DailyEarned);
    }

    [Fact]
    public async Task HangingClaimingAndReloadingPreserveProgress()
    {
        Player.SetRequestAdmin(false);
        using var db = new GameDbContext(new DbContextOptionsBuilder<GameDbContext>()
            .UseSqlite("Data Source=:memory:").Options);
        db.Database.OpenConnection();
        db.Database.EnsureCreated();
        var game = new GameService(db);
        var player = await game.CreateAsync("Giáng Sinh");
        game.ChooseStarter(player, "hoa", PetData.StarterEgg);
        player.NewbieQuestStep = NewbieQuestData.Total;
        var chestIndex = Array.FindIndex(DailyQuestData.DailyChests, chest => chest.Points == 100);
        for (var day = 0; day < 10; day++)
        {
            var date = Start.AddDays(day);
            foreach (var task in DailyQuestData.Tasks)
                GameService.RecordDailyAt(player, task.Id, task.Need, date);
            if (day == 0)
            {
                game.ClaimDqChestAt(player, 0, false, date);
                Assert.Equal(0, player.Christmas2026DailyEarned);
            }
            game.ClaimDqChestAt(player, chestIndex, false, date);
            Assert.Throws<GameException>(() => game.ClaimDqChestAt(player, chestIndex, false, date));
            Assert.Equal(day + 1, player.Christmas2026DailyEarned);
        }

        var now = Start.AddDays(9);
        Assert.Equal(new[] { 3, 5, 10 }, GameService.ChristmasStateAt(player, now).Milestones.Select(m => m.Points));
        Assert.Equal(10, player.Christmas2026DailyEarned);
        Assert.Throws<GameException>(() => game.ClaimChristmasAt(player, 0, now));
        Assert.Throws<GameException>(() => game.HangChristmasAt(player, null));
        game.HangChristmasAt(player, now);
        Assert.Equal(DailyQuestData.Tasks.Length * 10, player.Christmas2026Hung);
        var stones = player.Count("linh_thach");
        game.ClaimChristmasAt(player, 0, now);
        Assert.Equal(stones, player.Count("linh_thach"));
        Assert.Equal(2, player.Count(ChristmasEvent.Envelope));
        var (_, _, notice) = game.UseItem(player, ChristmasEvent.Envelope);
        Assert.Equal("chest:li_xi", notice!.Recipe);
        Assert.InRange(notice.Output.Qty, 1_000_000m, 100_000_000m);
        Assert.Equal(stones + notice.Output.Qty, player.Count("linh_thach"));
        game.UseItem(player, ChristmasEvent.Envelope);
        Assert.Throws<GameException>(() => game.UseItem(player, ChristmasEvent.Envelope));
        var after = player.Count("linh_thach");
        Assert.Throws<GameException>(() => game.ClaimChristmasAt(player, 0, now));
        Assert.Equal(after, player.Count("linh_thach"));
        Assert.Throws<GameException>(() => game.ClaimChristmasAt(player, 1, Start.AddDays(18)));
        var charms = player.Count(ForgeData.Rewind);
        var eggs = player.Count("thu_dan_thuong_co");
        game.ClaimChristmasAt(player, 1, now);
        Assert.Equal(eggs + 1, player.Count("thu_dan_thuong_co"));
        Assert.Throws<GameException>(() => game.UseItem(player, ChristmasEvent.GemChest9, choice: "gem_linh_lv10"));
        Assert.Equal(1, player.Count(ChristmasEvent.GemChest9));
        game.UseItem(player, ChristmasEvent.GemChest9, choice: "gem_linh_lv9");
        Assert.Equal(3, player.Count(ChristmasEvent.Envelope));
        Assert.Equal(charms + 3, player.Count(ForgeData.Rewind));
        var gems = player.Count("gem_linh_lv10");
        Assert.Equal(10, GameData.ItemById["gem_linh_lv10"].GemLevel);
        var premium = player.Count("thuong_pham_linh_thach");
        game.ClaimChristmasAt(player, 2, now);
        Assert.Throws<GameException>(() => game.ClaimChristmasAt(player, 2, now));
        Assert.Equal(8, player.Count(ChristmasEvent.Envelope));
        Assert.Equal(eggs + 4, player.Count("thu_dan_thuong_co"));
        Assert.Equal(3, player.Count(ChristmasEvent.GemChest10));
        Assert.Equal(premium + 20, player.Count("thuong_pham_linh_thach"));
        game.UseItem(player, ChristmasEvent.GemChest10, choice: "gem_linh_lv10");
        Assert.Equal(gems + 1, player.Count("gem_linh_lv10"));
        game.ClaimChristmasAt(player, 0, now, snow: true);
        Assert.Equal(10, player.Count(ChristmasEvent.Envelope));
        Assert.Throws<GameException>(() => game.ClaimChristmasAt(player, 0, now, snow: true));
        Assert.Equal(1, player.Christmas2026DailyClaimed);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var saved = await db.Players.FindAsync(player.Id);
        Assert.Equal(DailyQuestData.Tasks.Length * 10, saved!.Christmas2026Hung);
        Assert.Equal(7, saved.Christmas2026Claimed);

        Player.SetRequestAdmin(true);
        var admin = new Player();
        Assert.True(GameService.ChristmasStateAt(admin, null).AdminCanClaim);
        Assert.Throws<GameException>(() => game.ClaimChristmasAt(admin, 0, now, snow: true));
        game.ClaimChristmasAt(admin, 0, null);
        Assert.Equal(2, admin.Count(ChristmasEvent.Envelope));
        Assert.Throws<GameException>(() => game.ClaimChristmasAt(admin, 0, null));
    }
}
