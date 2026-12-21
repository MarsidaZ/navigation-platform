using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Navigation.Journeys.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitialJourneys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Journeys",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    StartLocation = table.Column<string>(type: "text", nullable: false),
                    StartTime = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ArrivalLocation = table.Column<string>(type: "text", nullable: false),
                    ArrivalTime = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    TransportationType = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    DistanceKm = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    IsDailyGoalAchieved = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    DeletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Journeys", x => x.Id);
                    table.CheckConstraint("CK_Journey_Distance", "\"DistanceKm\" > 0");
                    table.CheckConstraint("CK_Journey_Time", "\"ArrivalTime\" > \"StartTime\"");
                });

            migrationBuilder.CreateTable(
                name: "OutboxMessages",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "text", nullable: false),
                    Payload = table.Column<string>(type: "jsonb", nullable: false),
                    CorrelationId = table.Column<string>(type: "text", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PublishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    NextRetry = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutboxMessages", x => x.EventId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Journeys_ArrivalTime_Id",
                table: "Journeys",
                columns: new[] { "ArrivalTime", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Journeys_UserId_ArrivalTime_Id",
                table: "Journeys",
                columns: new[] { "UserId", "ArrivalTime", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_OutboxMessages_NextRetry",
                table: "OutboxMessages",
                column: "NextRetry",
                filter: "\"PublishedAt\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Journeys");

            migrationBuilder.DropTable(
                name: "OutboxMessages");
        }
    }
}
