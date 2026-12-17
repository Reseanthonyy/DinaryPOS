using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DinaryPOS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddShrinkagesModule : Migration
    {
        private static readonly string[] StatusCompletedAtColumns = ["Status", "CompletedAtUtc"];
        private static readonly string[] StatusUpdatedAtColumns = ["Status", "UpdatedAtUtc"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Shrinkages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Folio = table.Column<long>(type: "INTEGER", nullable: false),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: true),
                    UserNameSnapshot = table.Column<string>(type: "TEXT", maxLength: 150, nullable: true),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    TotalUnits = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    TotalCost = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    ItemsWithoutCostCount = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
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
                    ShrinkageId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProductId = table.Column<Guid>(type: "TEXT", nullable: false),
                    ProductName = table.Column<string>(type: "TEXT", maxLength: 200, nullable: false),
                    BarcodeSnapshot = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    SupplierNameSnapshot = table.Column<string>(type: "TEXT", maxLength: 150, nullable: true),
                    UnitSymbol = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Quantity = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    UnitSalePriceSnapshot = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    UnitCostSnapshot = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: true),
                    LineTotalCost = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShrinkageItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShrinkageItems_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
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
                name: "IX_Shrinkages_Folio",
                table: "Shrinkages",
                column: "Folio",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Shrinkages_Status_CompletedAtUtc",
                table: "Shrinkages",
                columns: StatusCompletedAtColumns);

            migrationBuilder.CreateIndex(
                name: "IX_Shrinkages_Status_UpdatedAtUtc",
                table: "Shrinkages",
                columns: StatusUpdatedAtColumns);

            migrationBuilder.CreateIndex(
                name: "IX_Shrinkages_UserId",
                table: "Shrinkages",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ShrinkageItems");

            migrationBuilder.DropTable(
                name: "Shrinkages");
        }
    }
}
