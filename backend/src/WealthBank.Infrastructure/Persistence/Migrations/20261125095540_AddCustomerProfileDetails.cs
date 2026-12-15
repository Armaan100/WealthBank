using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WealthBank.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerProfileDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "address_same_as_current",
                table: "customer_profiles",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "annual_income",
                table: "customer_profiles",
                type: "numeric(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "current_city",
                table: "customer_profiles",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "current_country",
                table: "customer_profiles",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "current_postal_code",
                table: "customer_profiles",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "current_state",
                table: "customer_profiles",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "current_street",
                table: "customer_profiles",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "date_of_birth",
                table: "customer_profiles",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "employer_name",
                table: "customer_profiles",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "employment",
                table: "customer_profiles",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "gender",
                table: "customer_profiles",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "gov_id_ciphertext",
                table: "customer_profiles",
                type: "character varying(1024)",
                maxLength: 1024,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "gov_id_hash",
                table: "customer_profiles",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "gov_id_masked",
                table: "customer_profiles",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "nationality",
                table: "customer_profiles",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "permanent_city",
                table: "customer_profiles",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "permanent_country",
                table: "customer_profiles",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "permanent_postal_code",
                table: "customer_profiles",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "permanent_state",
                table: "customer_profiles",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "permanent_street",
                table: "customer_profiles",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "updated_at_utc",
                table: "customer_profiles",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_customer_profiles_gov_id_hash",
                table: "customer_profiles",
                column: "gov_id_hash",
                unique: true,
                filter: "gov_id_hash IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_customer_profiles_gov_id_hash",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "address_same_as_current",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "annual_income",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "current_city",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "current_country",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "current_postal_code",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "current_state",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "current_street",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "date_of_birth",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "employer_name",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "employment",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "gender",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "gov_id_ciphertext",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "gov_id_hash",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "gov_id_masked",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "nationality",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "permanent_city",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "permanent_country",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "permanent_postal_code",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "permanent_state",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "permanent_street",
                table: "customer_profiles");

            migrationBuilder.DropColumn(
                name: "updated_at_utc",
                table: "customer_profiles");
        }
    }
}
