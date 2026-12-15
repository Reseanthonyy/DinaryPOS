using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DinaryPOS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCashRegisterModule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CashRegisterShiftId",
                table: "Sales",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CashRegisterFolioSnapshot",
                table: "Expenses",
                type: "TEXT",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CashRegisterMovementId",
                table: "Expenses",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CashRegisterShifts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Folio = table.Column<long>(type: "INTEGER", nullable: false),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: true),
                    UserNameSnapshot = table.Column<string>(type: "TEXT", maxLength: 150, nullable: true),
                    OpenedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ClosedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    OpeningFund = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    ExpectedCash = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: true),
                    ExpectedCard = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: true),
                    ExpectedTransfer = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: true),
                    CountedCash = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: true),
                    CountedCard = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: true),
                    CountedTransfer = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: true),
                    CashDifference = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: true),
                    CardDifference = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: true),
                    TransferDifference = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: true),
                    ClosingNotes = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CashRegisterShifts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CashRegisterShifts_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "CashRegisterMovements",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    CashRegisterShiftId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Type = table.Column<int>(type: "INTEGER", nullable: false),
                    WithdrawalReason = table.Column<int>(type: "INTEGER", nullable: true),
                    PaymentChannel = table.Column<int>(type: "INTEGER", nullable: false),
                    Amount = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    Concept = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    PurchaseId = table.Column<Guid>(type: "TEXT", nullable: true),
                    PurchaseFolioSnapshot = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    ExpenseId = table.Column<Guid>(type: "TEXT", nullable: true),
                    ExpenseCategoryNameSnapshot = table.Column<string>(type: "TEXT", maxLength: 80, nullable: true),
                    SaleId = table.Column<Guid>(type: "TEXT", nullable: true),
                    SaleFolioSnapshot = table.Column<string>(type: "TEXT", maxLength: 32, nullable: true),
                    UserId = table.Column<Guid>(type: "TEXT", nullable: true),
                    UserNameSnapshot = table.Column<string>(type: "TEXT", maxLength: 150, nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CashRegisterMovements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CashRegisterMovements_CashRegisterShifts_CashRegisterShiftId",
                        column: x => x.CashRegisterShiftId,
                        principalTable: "CashRegisterShifts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CashRegisterMovements_Expenses_ExpenseId",
                        column: x => x.ExpenseId,
                        principalTable: "Expenses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_CashRegisterMovements_Purchases_PurchaseId",
                        column: x => x.PurchaseId,
                        principalTable: "Purchases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_CashRegisterMovements_Sales_SaleId",
                        column: x => x.SaleId,
                        principalTable: "Sales",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_CashRegisterMovements_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Sales_CashRegisterShiftId",
                table: "Sales",
                column: "CashRegisterShiftId");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_CashRegisterMovementId",
                table: "Expenses",
                column: "CashRegisterMovementId");

            migrationBuilder.CreateIndex(
                name: "IX_CashRegisterMovements_CashRegisterShiftId",
                table: "CashRegisterMovements",
                column: "CashRegisterShiftId");

            migrationBuilder.CreateIndex(
                name: "IX_CashRegisterMovements_ExpenseId",
                table: "CashRegisterMovements",
                column: "ExpenseId");

            migrationBuilder.CreateIndex(
                name: "IX_CashRegisterMovements_PurchaseId",
                table: "CashRegisterMovements",
                column: "PurchaseId",
                unique: true,
                filter: "\"PurchaseId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CashRegisterMovements_SaleId",
                table: "CashRegisterMovements",
                column: "SaleId");

            migrationBuilder.CreateIndex(
                name: "IX_CashRegisterMovements_Type",
                table: "CashRegisterMovements",
                column: "Type");

            migrationBuilder.CreateIndex(
                name: "IX_CashRegisterMovements_UserId",
                table: "CashRegisterMovements",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_CashRegisterShifts_Folio",
                table: "CashRegisterShifts",
                column: "Folio",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CashRegisterShifts_OpenedAtUtc",
                table: "CashRegisterShifts",
                column: "OpenedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_CashRegisterShifts_Status",
                table: "CashRegisterShifts",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_CashRegisterShifts_UserId",
                table: "CashRegisterShifts",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_Sales_CashRegisterShifts_CashRegisterShiftId",
                table: "Sales",
                column: "CashRegisterShiftId",
                principalTable: "CashRegisterShifts",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Sales_CashRegisterShifts_CashRegisterShiftId",
                table: "Sales");

            migrationBuilder.DropTable(
                name: "CashRegisterMovements");

            migrationBuilder.DropTable(
                name: "CashRegisterShifts");

            migrationBuilder.DropIndex(
                name: "IX_Sales_CashRegisterShiftId",
                table: "Sales");

            migrationBuilder.DropIndex(
                name: "IX_Expenses_CashRegisterMovementId",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "CashRegisterShiftId",
                table: "Sales");

            migrationBuilder.DropColumn(
                name: "CashRegisterFolioSnapshot",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "CashRegisterMovementId",
                table: "Expenses");
        }
    }
}
