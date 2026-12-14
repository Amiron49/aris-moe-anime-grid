using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Aris.Moe.Anime.Grid.DataAccess.Sqlite.Migrations
{
    /// <inheritdoc />
    public partial class NerfVotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AnnounceVotes",
                table: "DiscordGuilds",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "NerfVotes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Identity = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    Label = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    Description = table.Column<string>(type: "TEXT", maxLength: 512, nullable: false),
                    RestrictionJson = table.Column<string>(type: "TEXT", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    EndsAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ClosedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Result = table.Column<string>(type: "TEXT", maxLength: 16, nullable: true),
                    Announce = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NerfVotes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RestrictionNerfs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Identity = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    Label = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    DropChance = table.Column<double>(type: "REAL", nullable: false),
                    VoteId = table.Column<Guid>(type: "TEXT", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RestrictionNerfs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "NerfBallots",
                columns: table => new
                {
                    VoteId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PlayerId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Level = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                    CastAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NerfBallots", x => new { x.VoteId, x.PlayerId });
                    table.ForeignKey(
                        name: "FK_NerfBallots_NerfVotes_VoteId",
                        column: x => x.VoteId,
                        principalTable: "NerfVotes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_NerfBallots_PlayerId",
                table: "NerfBallots",
                column: "PlayerId");

            migrationBuilder.CreateIndex(
                name: "IX_NerfVotes_ClosedAt",
                table: "NerfVotes",
                column: "ClosedAt");

            migrationBuilder.CreateIndex(
                name: "IX_RestrictionNerfs_Identity",
                table: "RestrictionNerfs",
                column: "Identity",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "NerfBallots");

            migrationBuilder.DropTable(
                name: "RestrictionNerfs");

            migrationBuilder.DropTable(
                name: "NerfVotes");

            migrationBuilder.DropColumn(
                name: "AnnounceVotes",
                table: "DiscordGuilds");
        }
    }
}
