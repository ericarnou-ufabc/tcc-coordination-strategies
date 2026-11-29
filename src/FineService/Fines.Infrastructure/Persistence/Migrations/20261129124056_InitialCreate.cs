using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Fines.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "fine",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "clock_timestamp()"),
                    raw_payload = table.Column<string>(type: "jsonb", nullable: false),
                    issuing_authority = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    notice_number = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    license_plate = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    infraction_code = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    notified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    delivered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: true),
                    rental_id = table.Column<Guid>(type: "uuid", nullable: true),
                    driver_id = table.Column<Guid>(type: "uuid", nullable: true),
                    severity = table.Column<string>(type: "text", nullable: true),
                    points = table.Column<int>(type: "integer", nullable: true),
                    amount = table.Column<decimal>(type: "numeric(10,2)", nullable: true),
                    capture_outcome = table.Column<string>(type: "text", nullable: true),
                    vehicle_identification_outcome = table.Column<string>(type: "text", nullable: true),
                    driver_identification_outcome = table.Column<string>(type: "text", nullable: true),
                    classification_outcome = table.Column<string>(type: "text", nullable: true),
                    deadline_check_outcome = table.Column<string>(type: "text", nullable: true),
                    routing_decision = table.Column<string>(type: "text", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_fine", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "infraction_type",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(6)", maxLength: 6, nullable: false),
                    description = table.Column<string>(type: "text", nullable: false),
                    severity = table.Column<string>(type: "text", nullable: false),
                    multiplier = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_infraction_type", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "orchestration_state",
                columns: table => new
                {
                    fine_id = table.Column<Guid>(type: "uuid", nullable: false),
                    last_step = table.Column<int>(type: "integer", nullable: false),
                    last_outcome = table.Column<string>(type: "text", nullable: false),
                    next_step = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_orchestration_state", x => x.fine_id);
                    table.ForeignKey(
                        name: "FK_orchestration_state_fine_fine_id",
                        column: x => x.fine_id,
                        principalTable: "fine",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "processing_history",
                columns: table => new
                {
                    fine_id = table.Column<Guid>(type: "uuid", nullable: false),
                    step = table.Column<int>(type: "integer", nullable: false),
                    outcome = table.Column<string>(type: "text", nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_processing_history", x => new { x.fine_id, x.step });
                    table.ForeignKey(
                        name: "FK_processing_history_fine_fine_id",
                        column: x => x.fine_id,
                        principalTable: "fine",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_fine_issuing_authority_notice_number_received_at_id",
                table: "fine",
                columns: new[] { "issuing_authority", "notice_number", "received_at", "id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "infraction_type");

            migrationBuilder.DropTable(
                name: "orchestration_state");

            migrationBuilder.DropTable(
                name: "processing_history");

            migrationBuilder.DropTable(
                name: "fine");
        }
    }
}
