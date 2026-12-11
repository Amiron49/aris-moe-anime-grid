using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aris.Moe.Anime.Grid.DataAccess.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class TemporaryGrids : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TemporaryGrids",
                columns: table => new
                {
                    GridDefinitionId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    Token = table.Column<Guid>(type: "TEXT", nullable: false),
                    OwnerId = table.Column<Guid>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ExpiresAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TemporaryGrids", x => x.GridDefinitionId);
                    table.ForeignKey(
                        name: "FK_TemporaryGrids_Grids_GridDefinitionId",
                        column: x => x.GridDefinitionId,
                        principalTable: "Grids",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TemporaryGrids_ExpiresAt",
                table: "TemporaryGrids",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_TemporaryGrids_OwnerId_Kind",
                table: "TemporaryGrids",
                columns: new[] { "OwnerId", "Kind" });

            migrationBuilder.CreateIndex(
                name: "IX_TemporaryGrids_Token",
                table: "TemporaryGrids",
                column: "Token",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TemporaryGrids");
        }
    }
}
