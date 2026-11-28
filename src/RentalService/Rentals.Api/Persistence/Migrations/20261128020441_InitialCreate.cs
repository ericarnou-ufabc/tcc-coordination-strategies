using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rentals.Api.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:btree_gist", ",,");

            migrationBuilder.CreateTable(
                name: "rental",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: false),
                    driver_id = table.Column<Guid>(type: "uuid", nullable: false),
                    start_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    end_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_rental", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_rental_vehicle_id_start_at_end_at",
                table: "rental",
                columns: new[] { "vehicle_id", "start_at", "end_at" });

            // ADR 0014 (hand-written, the only manual part of this generated migration): rentals of a
            // vehicle never overlap; the [) bound matches R7 and a NULL end is unbounded (ongoing).
            migrationBuilder.Sql(
                "ALTER TABLE rental ADD CONSTRAINT rental_no_overlap " +
                "EXCLUDE USING gist (vehicle_id WITH =, tstzrange(start_at, end_at, '[)') WITH &&);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE rental DROP CONSTRAINT rental_no_overlap;");

            migrationBuilder.DropTable(
                name: "rental");
        }
    }
}
