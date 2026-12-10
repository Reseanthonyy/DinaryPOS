using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DinaryPOS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RemoveShrinkageModule : Migration
    {
        private static readonly string[] StatusUpdatedAtColumns = ["Status", "UpdatedAtUtc"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ShrinkageItems");

            migrationBuilder.DropTable(
                name: "Shrinkages");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Shrinkages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    Folio = table.Column<long>(type: "INTEGER", nullable: false),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    TotalCostLoss = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    TotalSaleValueLoss = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    TotalUnits = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: true),
                    UserNameSnapshot = table.Column<string>(type: "TEXT", maxLength: 150, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Shrinkages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Shrinkages_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ShrinkageItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ActualStockDeducted = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: true),
                    BarcodeSnapshot = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    PreviousStockSnapshot = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: true),
                    ProductId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProductName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    Quantity = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    ShrinkageId = table.Column<Guid>(type: "TEXT", nullable: false),
                    SupplierNameSnapshot = table.Column<string>(type: "TEXT", maxLength: 150, nullable: true),
                    TotalCostLoss = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    TotalSaleValueLoss = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    UnitCostSnapshot = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    UnitSalePriceSnapshot = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    UnitSymbol = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShrinkageItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShrinkageItems_Shrinkages_ShrinkageId",
                        column: x => x.ShrinkageId,
                        principalTable: "Shrinkages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ShrinkageItems_ProductId",
                table: "ShrinkageItems",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_ShrinkageItems_ShrinkageId",
                table: "ShrinkageItems",
                column: "ShrinkageId");

            migrationBuilder.CreateIndex(
                name: "IX_Shrinkages_CompletedAtUtc",
                table: "Shrinkages",
                column: "CompletedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_Shrinkages_Folio",
                table: "Shrinkages",
                column: "Folio",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Shrinkages_Status_UpdatedAtUtc",
                table: "Shrinkages",
                columns: StatusUpdatedAtColumns);

            migrationBuilder.CreateIndex(
                name: "IX_Shrinkages_UserId",
                table: "Shrinkages",
                column: "UserId");
        }
    }
}
