using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aris.Moe.Anime.Grid.DataAccess.Postgresql.Migrations
{
    /// <inheritdoc />
    public partial class DailyPuzzleAndGameplay : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DailyChallenges_GridDefinitionId",
                table: "DailyChallenges");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "AnimeGrids",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FinishedAt",
                table: "AnimeGrids",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "GaveUp",
                table: "AnimeGrids",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "GuessCount",
                table: "AnimeGrids",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "CellScore",
                table: "AnimeGridEntries",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "Guesses",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AnimeGridId = table.Column<Guid>(type: "uuid", nullable: false),
                    CellIndex = table.Column<int>(type: "integer", nullable: false),
                    AnimeId = table.Column<int>(type: "integer", nullable: false),
                    IsCorrect = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Guesses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Guesses_AnimeGrids_AnimeGridId",
                        column: x => x.AnimeGridId,
                        principalTable: "AnimeGrids",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DailyChallenges_GridDefinitionId",
                table: "DailyChallenges",
                column: "GridDefinitionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AnimeGridOwners_OwnerId",
                table: "AnimeGridOwners",
                column: "OwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_Guesses_AnimeGridId",
                table: "Guesses",
                column: "AnimeGridId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Guesses");

            migrationBuilder.DropIndex(
                name: "IX_DailyChallenges_GridDefinitionId",
                table: "DailyChallenges");

            migrationBuilder.DropIndex(
                name: "IX_AnimeGridOwners_OwnerId",
                table: "AnimeGridOwners");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "AnimeGrids");

            migrationBuilder.DropColumn(
                name: "FinishedAt",
                table: "AnimeGrids");

            migrationBuilder.DropColumn(
                name: "GaveUp",
                table: "AnimeGrids");

            migrationBuilder.DropColumn(
                name: "GuessCount",
                table: "AnimeGrids");

            migrationBuilder.DropColumn(
                name: "CellScore",
                table: "AnimeGridEntries");

            migrationBuilder.CreateIndex(
                name: "IX_DailyChallenges_GridDefinitionId",
                table: "DailyChallenges",
                column: "GridDefinitionId");
        }
    }
}
