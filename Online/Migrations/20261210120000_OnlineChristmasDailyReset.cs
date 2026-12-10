using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VanDao.Data;

namespace VanDao.Online.Migrations;

[DbContext(typeof(GameDbContext))]
[Migration("20261210120000_OnlineChristmasDailyReset")]
public class OnlineChristmasDailyReset : Migration
{
    private static readonly string[] Columns = { "Christmas2026DailyEarned", "Christmas2026DailyHung", "Christmas2026DailyClaimed" };

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var column in Columns)
            migrationBuilder.AddColumn<int>(name: column, schema: "game", table: "Players",
                type: "integer", nullable: false, defaultValue: 0);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var column in Columns)
            migrationBuilder.DropColumn(name: column, schema: "game", table: "Players");
    }
}
