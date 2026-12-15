using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace WealthBank.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReferenceCounterPerYear : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropSequence(
                name: "application_reference_seq");

            migrationBuilder.Sql(
                """
                CREATE TABLE application_reference_counters (
                    year integer NOT NULL PRIMARY KEY,
                    last_value bigint NOT NULL
                );
                """);

            // Seed each year's counter from whatever reference numbers the OLD
            // global sequence already handed out under that year - otherwise
            // the first submission of each year would collide with an
            // existing "APP-{year}-000001" and fail its unique constraint.
            migrationBuilder.Sql(
                """
                INSERT INTO application_reference_counters (year, last_value)
                SELECT
                    substring(reference_number from 5 for 4)::integer AS year,
                    MAX(substring(reference_number from 10)::bigint) AS last_value
                FROM applications
                WHERE reference_number IS NOT NULL
                GROUP BY substring(reference_number from 5 for 4)::integer;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TABLE application_reference_counters;");

            migrationBuilder.CreateSequence(
                name: "application_reference_seq");
        }
    }
}
