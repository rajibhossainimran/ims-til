using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase3Inventory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "stock_lots",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false),
                    LotNo = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    ItemId = table.Column<long>(type: "bigint", nullable: false),
                    Source = table.Column<int>(type: "integer", nullable: false),
                    PurchaseItemId = table.Column<long>(type: "bigint", nullable: true),
                    ReceivedDate = table.Column<DateOnly>(type: "date", nullable: false),
                    UnitCost = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    BatchNo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_lots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_stock_lots_items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_lots_purchase_items_PurchaseItemId",
                        column: x => x.PurchaseItemId,
                        principalTable: "purchase_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "item_serials",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false),
                    ItemId = table.Column<long>(type: "bigint", nullable: false),
                    SerialNo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    LotId = table.Column<long>(type: "bigint", nullable: false),
                    StoreId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_item_serials", x => x.Id);
                    table.ForeignKey(
                        name: "FK_item_serials_items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_item_serials_stock_lots_LotId",
                        column: x => x.LotId,
                        principalTable: "stock_lots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_item_serials_stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_balances",
                columns: table => new
                {
                    StoreId = table.Column<long>(type: "bigint", nullable: false),
                    LotId = table.Column<long>(type: "bigint", nullable: false),
                    Condition = table.Column<int>(type: "integer", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_balances", x => new { x.StoreId, x.LotId, x.Condition });
                    table.CheckConstraint("CK_stock_balances_Quantity", "\"Quantity\" >= 0");
                    table.ForeignKey(
                        name: "FK_stock_balances_stock_lots_LotId",
                        column: x => x.LotId,
                        principalTable: "stock_lots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_balances_stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_ledger",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false),
                    PostedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    StoreId = table.Column<long>(type: "bigint", nullable: false),
                    LotId = table.Column<long>(type: "bigint", nullable: false),
                    Condition = table.Column<int>(type: "integer", nullable: false),
                    MovementType = table.Column<int>(type: "integer", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    BalanceAfter = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    SourceLineId = table.Column<long>(type: "bigint", nullable: false),
                    DocumentNo = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    PostedBy = table.Column<long>(type: "bigint", nullable: true),
                    Remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_ledger", x => x.Id);
                    table.ForeignKey(
                        name: "FK_stock_ledger_stock_lots_LotId",
                        column: x => x.LotId,
                        principalTable: "stock_lots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_ledger_stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_item_serials_ItemId_SerialNo",
                table: "item_serials",
                columns: new[] { "ItemId", "SerialNo" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_item_serials_LotId",
                table: "item_serials",
                column: "LotId");

            migrationBuilder.CreateIndex(
                name: "IX_item_serials_StoreId",
                table: "item_serials",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_balances_LotId",
                table: "stock_balances",
                column: "LotId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_ledger_LotId",
                table: "stock_ledger",
                column: "LotId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_ledger_MovementType_SourceLineId_StoreId_LotId_Condit~",
                table: "stock_ledger",
                columns: new[] { "MovementType", "SourceLineId", "StoreId", "LotId", "Condition" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_ledger_StoreId_PostedAt",
                table: "stock_ledger",
                columns: new[] { "StoreId", "PostedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_lots_ItemId",
                table: "stock_lots",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_lots_LotNo",
                table: "stock_lots",
                column: "LotNo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_lots_PurchaseItemId",
                table: "stock_lots",
                column: "PurchaseItemId",
                unique: true);

            // The ledger is append-only, whatever code or tool connects.
            migrationBuilder.Sql("""
                CREATE FUNCTION stock_ledger_append_only() RETURNS trigger LANGUAGE plpgsql AS $$
                BEGIN
                    RAISE EXCEPTION 'stock_ledger is append-only';
                END $$;
                CREATE TRIGGER stock_ledger_no_change BEFORE UPDATE OR DELETE ON stock_ledger
                    FOR EACH ROW EXECUTE FUNCTION stock_ledger_append_only();
                CREATE TRIGGER stock_ledger_no_truncate BEFORE TRUNCATE ON stock_ledger
                    FOR EACH STATEMENT EXECUTE FUNCTION stock_ledger_append_only();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER stock_ledger_no_change ON stock_ledger; DROP TRIGGER stock_ledger_no_truncate ON stock_ledger; DROP FUNCTION stock_ledger_append_only();");

            migrationBuilder.DropTable(
                name: "item_serials");

            migrationBuilder.DropTable(
                name: "stock_balances");

            migrationBuilder.DropTable(
                name: "stock_ledger");

            migrationBuilder.DropTable(
                name: "stock_lots");
        }
    }
}
