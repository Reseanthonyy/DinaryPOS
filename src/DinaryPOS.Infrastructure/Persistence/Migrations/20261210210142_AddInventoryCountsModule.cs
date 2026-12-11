using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DinaryPOS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInventoryCountsModule : Migration
    {
        private static readonly string[] StatusUpdatedAtColumns = ["Status", "UpdatedAtUtc"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "InventoryCounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Folio = table.Column<long>(type: "INTEGER", nullable: false),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: true),
                    UserNameSnapshot = table.Column<string>(type: "TEXT", maxLength: 150, nullable: true),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    TotalOverageUnits = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    TotalShortageUnits = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    NetUnitDifference = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    TotalCostDifference = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryCounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InventoryCounts_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "InventoryCountItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    InventoryCountId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProductId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProductName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    BarcodeSnapshot = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    SupplierNameSnapshot = table.Column<string>(type: "TEXT", maxLength: 150, nullable: true),
                    UnitSymbol = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    PreviousStockSnapshot = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    CountedQuantity = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    Difference = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    UnitCostSnapshot = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: true),
                    CostDifference = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryCountItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_InventoryCountItems_InventoryCounts_InventoryCountId",
                        column: x => x.InventoryCountId,
                        principalTable: "InventoryCounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryCountItems_InventoryCountId",
                table: "InventoryCountItems",
                column: "InventoryCountId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryCountItems_ProductId",
                table: "InventoryCountItems",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryCounts_CompletedAtUtc",
                table: "InventoryCounts",
                column: "CompletedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_InventoryCounts_Folio",
                table: "InventoryCounts",
                column: "Folio",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InventoryCounts_Status_UpdatedAtUtc",
                table: "InventoryCounts",
                columns: StatusUpdatedAtColumns);

            migrationBuilder.CreateIndex(
                name: "IX_InventoryCounts_UserId",
                table: "InventoryCounts",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InventoryCountItems");

            migrationBuilder.DropTable(
                name: "InventoryCounts");
        }
    }
}
