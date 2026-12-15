using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WealthBank.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddKycAssignment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "assigned_kyc_officer_user_id",
                table: "customer_profiles",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "kyc_access_requests",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    requested_by_officer_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    routed_to_admin_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<int>(type: "integer", nullable: false),
                    requested_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    decided_at_utc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    decided_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decision_note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kyc_access_requests", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_kyc_access_requests_customer_user_id_requested_by_officer_u",
                table: "kyc_access_requests",
                columns: new[] { "customer_user_id", "requested_by_officer_user_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_kyc_access_requests_routed_to_admin_user_id_status",
                table: "kyc_access_requests",
                columns: new[] { "routed_to_admin_user_id", "status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "kyc_access_requests");

            migrationBuilder.DropColumn(
                name: "assigned_kyc_officer_user_id",
                table: "customer_profiles");
        }
    }
}
