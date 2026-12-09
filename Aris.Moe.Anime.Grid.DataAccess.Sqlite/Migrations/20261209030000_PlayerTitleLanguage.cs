using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aris.Moe.Anime.Grid.DataAccess.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class PlayerTitleLanguage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "TitleLanguage",
                table: "Players",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TitleLanguage",
                table: "Players");
        }
    }
}
