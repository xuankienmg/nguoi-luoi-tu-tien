using Microsoft.EntityFrameworkCore;
using VanDao.Data;
using VanDao.Game;

namespace GemSystemTests;

/// <summary>Đổi vé "Tối đa": không vượt số lượt quay còn lại trong ngày (trừ vé đang có).</summary>
public class SpinTicketMaxBuyTests : IDisposable
{
    private readonly GameDbContext db = new(new DbContextOptionsBuilder<GameDbContext>().UseSqlite("Data Source=:memory:").Options);
    public void Dispose() => db.Dispose();
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 5, 0, 0, TimeSpan.Zero);

    private async Task<(GameService Game, Player P)> Setup()
    {
        db.Database.OpenConnection(); db.Database.EnsureCreated();
        var game = new GameService(db);
        var p = await game.CreateAsync("Ve");
        game.ChooseStarter(p, "hoa", PetData.StarterEgg);
        p.Add("linh_thach", -p.Count("linh_thach"));
        return (game, p);
    }

    [Fact]
    public async Task MaxIsCappedByDailyRemainingMinusHeldTickets()
    {
        var (game, p) = await Setup();
        p.Add("linh_thach", (long)GameData.SpinTicketPrice * 5000);
        p.SpinDay = "2026-12-02"; p.SpinDailyUsed = GameService.SpinDailyLimit - 30;
        p.Add(GameData.SpinTicket, 10 - p.Count(GameData.SpinTicket));
        game.BuySpinTicket(p, 0, now: Now);
        Assert.Equal(30, p.Count(GameData.SpinTicket));
        Assert.Throws<GameException>(() => game.BuySpinTicket(p, 0, now: Now));
        game.BuySpinTicket(p, 1, now: Now);   // đổi số cụ thể vẫn được
        Assert.Equal(31, p.Count(GameData.SpinTicket));
    }

    [Fact]
    public async Task MaxIsCappedByStones()
    {
        var (game, p) = await Setup();
        p.Add("linh_thach", (long)GameData.SpinTicketPrice * 7);
        p.Add(GameData.SpinTicket, -p.Count(GameData.SpinTicket));
        game.BuySpinTicket(p, 0, now: Now);
        Assert.Equal(7, p.Count(GameData.SpinTicket));
    }
}
