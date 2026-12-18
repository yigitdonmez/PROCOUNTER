using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CalorieTracker.Api.Migrations
{
    /// <inheritdoc />
    public partial class ConsumedDateAsDate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Days were stored as midnight in the writer's time zone. Adding 12 hours before taking the date keeps
            // the intended day whether the row was written by the UTC server or by a local machine (e.g. UTC+3).
            migrationBuilder.Sql(
                """
                ALTER TABLE "FoodItems"
                ALTER COLUMN "ConsumedDate" TYPE date
                USING (("ConsumedDate" AT TIME ZONE 'UTC') + interval '12 hours')::date;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                ALTER TABLE "FoodItems"
                ALTER COLUMN "ConsumedDate" TYPE timestamp with time zone
                USING "ConsumedDate"::timestamp AT TIME ZONE 'UTC';
                """);
        }
    }
}
