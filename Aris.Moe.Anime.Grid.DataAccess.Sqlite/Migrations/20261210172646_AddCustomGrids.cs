using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aris.Moe.Anime.Grid.DataAccess.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomGrids : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CustomGrids",
                columns: table => new
                {
                    GridDefinitionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomGrids", x => x.GridDefinitionId);
                    table.ForeignKey(
                        name: "FK_CustomGrids_Grids_GridDefinitionId",
                        column: x => x.GridDefinitionId,
                        principalTable: "Grids",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CustomGrids");
        }
    }
}
