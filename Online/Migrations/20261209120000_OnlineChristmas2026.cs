using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VanDao.Data;

namespace VanDao.Online.Migrations;

[DbContext(typeof(GameDbContext))]
[Migration("20261209120000_OnlineChristmas2026")]
public class OnlineChristmas2026 : Migration
{
    private static readonly string[] Columns = { "Christmas2026Earned", "Christmas2026Hung", "Christmas2026Claimed" };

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
