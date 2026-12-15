using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WealthBank.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAdminHierarchy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "created_by_admin_user_id",
                table: "staff_profiles",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_staff_profiles_created_by_admin_user_id",
                table: "staff_profiles",
                column: "created_by_admin_user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_staff_profiles_created_by_admin_user_id",
                table: "staff_profiles");

            migrationBuilder.DropColumn(
                name: "created_by_admin_user_id",
                table: "staff_profiles");
        }
    }
}
