using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Aris.Moe.Anime.Grid.DataAccess.Postgresql.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Animes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Animes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Grids",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ColumnsJson = table.Column<string>(type: "text", nullable: false),
                    RowsJson = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Grids", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AnimeGrids",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    GridDefinitionId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnimeGrids", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AnimeGrids_Grids_GridDefinitionId",
                        column: x => x.GridDefinitionId,
                        principalTable: "Grids",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DailyChallenges",
                columns: table => new
                {
                    Date = table.Column<DateOnly>(type: "date", nullable: false),
                    GridDefinitionId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DailyChallenges", x => x.Date);
                    table.ForeignKey(
                        name: "FK_DailyChallenges_Grids_GridDefinitionId",
                        column: x => x.GridDefinitionId,
                        principalTable: "Grids",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AnimeGridEntries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AnimeGridId = table.Column<Guid>(type: "uuid", nullable: false),
                    Index = table.Column<int>(type: "integer", nullable: false),
                    AnimeInfoId = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnimeGridEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AnimeGridEntries_AnimeGrids_AnimeGridId",
                        column: x => x.AnimeGridId,
                        principalTable: "AnimeGrids",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AnimeGridEntries_Animes_AnimeInfoId",
                        column: x => x.AnimeInfoId,
                        principalTable: "Animes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AnimeGridOwners",
                columns: table => new
                {
                    AnimeGridId = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnimeGridOwners", x => x.AnimeGridId);
                    table.ForeignKey(
                        name: "FK_AnimeGridOwners_AnimeGrids_AnimeGridId",
                        column: x => x.AnimeGridId,
                        principalTable: "AnimeGrids",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AnimeGridEntries_AnimeGridId",
                table: "AnimeGridEntries",
                column: "AnimeGridId");

            migrationBuilder.CreateIndex(
                name: "IX_AnimeGridEntries_AnimeInfoId",
                table: "AnimeGridEntries",
                column: "AnimeInfoId");

            migrationBuilder.CreateIndex(
                name: "IX_AnimeGrids_GridDefinitionId",
                table: "AnimeGrids",
                column: "GridDefinitionId");

            migrationBuilder.CreateIndex(
                name: "IX_DailyChallenges_GridDefinitionId",
                table: "DailyChallenges",
                column: "GridDefinitionId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AnimeGridEntries");

            migrationBuilder.DropTable(
                name: "AnimeGridOwners");

            migrationBuilder.DropTable(
                name: "DailyChallenges");

            migrationBuilder.DropTable(
                name: "Animes");

            migrationBuilder.DropTable(
                name: "AnimeGrids");

            migrationBuilder.DropTable(
                name: "Grids");
        }
    }
}
