using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DinaryPOS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddExpensesAndShrinkageModules : Migration
    {
        private static readonly string[] ExpenseRecurringPeriodColumns = ["RecurringExpenseId", "RecurringPeriodDate"];
        private static readonly string[] RecurringActiveDueDateColumns = ["IsActive", "NextDueDate"];
        private static readonly string[] ShrinkageStatusUpdatedColumns = ["Status", "UpdatedAtUtc"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ExpenseCategories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 80, nullable: false),
                    IsSystem = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ExpenseCategories", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Shrinkages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Folio = table.Column<long>(type: "INTEGER", nullable: false),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    TotalUnits = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: false),
                    TotalCostLoss = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    TotalSaleValueLoss = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    CompletedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Shrinkages", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RecurringExpenses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Concept = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    ExpenseCategoryId = table.Column<Guid>(type: "TEXT", nullable: true),
                    IsFixedAmount = table.Column<bool>(type: "INTEGER", nullable: false),
                    DefaultAmount = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: true),
                    Period = table.Column<int>(type: "INTEGER", nullable: false),
                    AnchorDayOfMonth = table.Column<int>(type: "INTEGER", nullable: false),
                    NextDueDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    AutoRegister = table.Column<bool>(type: "INTEGER", nullable: false),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    LastProcessedDueDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecurringExpenses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RecurringExpenses_ExpenseCategories_ExpenseCategoryId",
                        column: x => x.ExpenseCategoryId,
                        principalTable: "ExpenseCategories",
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
                    UnitCostSnapshot = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    UnitSalePriceSnapshot = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    TotalCostLoss = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    TotalSaleValueLoss = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    PreviousStockSnapshot = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: true),
                    ActualStockDeducted = table.Column<decimal>(type: "TEXT", precision: 18, scale: 4, nullable: true)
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

            migrationBuilder.CreateTable(
                name: "Expenses",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Concept = table.Column<string>(type: "TEXT", maxLength: 150, nullable: false),
                    ExpenseCategoryId = table.Column<Guid>(type: "TEXT", nullable: true),
                    Amount = table.Column<decimal>(type: "TEXT", precision: 18, scale: 2, nullable: false),
                    ExpenseDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Frequency = table.Column<int>(type: "INTEGER", nullable: false),
                    Notes = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    RecurringExpenseId = table.Column<Guid>(type: "TEXT", nullable: true),
                    RecurringPeriodDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Expenses", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Expenses_ExpenseCategories_ExpenseCategoryId",
                        column: x => x.ExpenseCategoryId,
                        principalTable: "ExpenseCategories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Expenses_RecurringExpenses_RecurringExpenseId",
                        column: x => x.RecurringExpenseId,
                        principalTable: "RecurringExpenses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ExpenseCategories_Name",
                table: "ExpenseCategories",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_ExpenseCategoryId",
                table: "Expenses",
                column: "ExpenseCategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_ExpenseDate",
                table: "Expenses",
                column: "ExpenseDate");

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_RecurringExpenseId_RecurringPeriodDate",
                table: "Expenses",
                columns: ExpenseRecurringPeriodColumns,
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RecurringExpenses_ExpenseCategoryId",
                table: "RecurringExpenses",
                column: "ExpenseCategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_RecurringExpenses_IsActive_NextDueDate",
                table: "RecurringExpenses",
                columns: RecurringActiveDueDateColumns);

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
                columns: ShrinkageStatusUpdatedColumns);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Expenses");

            migrationBuilder.DropTable(
                name: "ShrinkageItems");

            migrationBuilder.DropTable(
                name: "RecurringExpenses");

            migrationBuilder.DropTable(
                name: "Shrinkages");

            migrationBuilder.DropTable(
                name: "ExpenseCategories");
        }
    }
}
