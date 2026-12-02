using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using VanDao.Data;

namespace VanDao.Online.Migrations;

[DbContext(typeof(GameDbContext))]
[Migration("20261202120000_OnlineDongPhu")]
public class OnlineDongPhu : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.AddColumn<string>(name: "DongPhuState", schema: "game", table: "Players", type: "text", nullable: false, defaultValue: "");
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropColumn(name: "DongPhuState", schema: "game", table: "Players");
}
