using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WealthBank.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddApplicationReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "assigned_officer_user_id",
                table: "applications",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "rejection_reason_code",
                table: "applications",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_applications_assigned_officer_user_id",
                table: "applications",
                column: "assigned_officer_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_applications_status",
                table: "applications",
                column: "status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_applications_assigned_officer_user_id",
                table: "applications");

            migrationBuilder.DropIndex(
                name: "ix_applications_status",
                table: "applications");

            migrationBuilder.DropColumn(
                name: "assigned_officer_user_id",
                table: "applications");

            migrationBuilder.DropColumn(
                name: "rejection_reason_code",
                table: "applications");
        }
    }
}
