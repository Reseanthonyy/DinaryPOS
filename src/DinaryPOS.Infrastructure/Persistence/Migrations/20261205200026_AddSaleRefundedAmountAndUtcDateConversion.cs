using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DinaryPOS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSaleRefundedAmountAndUtcDateConversion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "RefundedAmount",
                table: "Sales",
                type: "TEXT",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            // Normalize legacy DateTimeOffset ISO strings to EF Core SQLite UTC DateTime format for indexed range queries
            migrationBuilder.Sql(
                """
                UPDATE "Sales"
                SET "SoldAtUtc" = REPLACE(REPLACE("SoldAtUtc", '+00:00', ''), 'T', ' ')
                WHERE "SoldAtUtc" LIKE '%+00:00%' OR "SoldAtUtc" LIKE '%T%';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RefundedAmount",
                table: "Sales");
        }
    }
}
