using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase4Transfers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Condition",
                table: "item_serials",
                type: "integer",
                nullable: false,
                defaultValue: 1); // Good

            migrationBuilder.CreateTable(
                name: "damage_resolutions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false),
                    StoreId = table.Column<long>(type: "bigint", nullable: false),
                    LotId = table.Column<long>(type: "bigint", nullable: false),
                    Action = table.Column<int>(type: "integer", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    SerialNumbers = table.Column<List<string>>(type: "text[]", nullable: false),
                    Remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    ResolvedBy = table.Column<long>(type: "bigint", nullable: false),
                    ResolvedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_damage_resolutions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_damage_resolutions_stock_lots_LotId",
                        column: x => x.LotId,
                        principalTable: "stock_lots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_damage_resolutions_stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_transfers",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false),
                    Type = table.Column<int>(type: "integer", nullable: false),
                    VoucherNo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    FromStoreId = table.Column<long>(type: "bigint", nullable: false),
                    ToStoreId = table.Column<long>(type: "bigint", nullable: true),
                    RecipientUserId = table.Column<long>(type: "bigint", nullable: true),
                    RecipientDepartmentId = table.Column<long>(type: "bigint", nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    Remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Round = table.Column<int>(type: "integer", nullable: false),
                    SubmittedBy = table.Column<long>(type: "bigint", nullable: true),
                    LastEditedBy = table.Column<long>(type: "bigint", nullable: true),
                    DispatchedBy = table.Column<long>(type: "bigint", nullable: true),
                    DispatchedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_transfers", x => x.Id);
                    table.CheckConstraint("CK_stock_transfers_Recipient", "(\"Type\" = 2 AND num_nonnulls(\"ToStoreId\") = 1 AND num_nonnulls(\"RecipientUserId\", \"RecipientDepartmentId\") = 0) OR (\"Type\" = 3 AND num_nonnulls(\"ToStoreId\") = 0 AND num_nonnulls(\"RecipientUserId\", \"RecipientDepartmentId\") = 1)");
                    table.ForeignKey(
                        name: "FK_stock_transfers_departments_RecipientDepartmentId",
                        column: x => x.RecipientDepartmentId,
                        principalTable: "departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_transfers_stores_FromStoreId",
                        column: x => x.FromStoreId,
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_transfers_stores_ToStoreId",
                        column: x => x.ToStoreId,
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_transfers_users_RecipientUserId",
                        column: x => x.RecipientUserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "receipts",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false),
                    ReceiptNo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    TransferId = table.Column<long>(type: "bigint", nullable: false),
                    ReceivedBy = table.Column<long>(type: "bigint", nullable: false),
                    ReceivedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receipts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_receipts_stock_transfers_TransferId",
                        column: x => x.TransferId,
                        principalTable: "stock_transfers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_transfer_items",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false),
                    TransferId = table.Column<long>(type: "bigint", nullable: false),
                    ItemId = table.Column<long>(type: "bigint", nullable: false),
                    LotId = table.Column<long>(type: "bigint", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    SerialNumbers = table.Column<List<string>>(type: "text[]", nullable: false),
                    GoodQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    DamagedQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    ShortQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_transfer_items", x => x.Id);
                    table.CheckConstraint("CK_stock_transfer_items_Quantity", "\"Quantity\" > 0 AND \"GoodQuantity\" >= 0 AND \"DamagedQuantity\" >= 0 AND \"ShortQuantity\" >= 0 AND \"GoodQuantity\" + \"DamagedQuantity\" + \"ShortQuantity\" <= \"Quantity\"");
                    table.ForeignKey(
                        name: "FK_stock_transfer_items_items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_transfer_items_stock_lots_LotId",
                        column: x => x.LotId,
                        principalTable: "stock_lots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_transfer_items_stock_transfers_TransferId",
                        column: x => x.TransferId,
                        principalTable: "stock_transfers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "receipt_items",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false),
                    ReceiptId = table.Column<long>(type: "bigint", nullable: false),
                    TransferItemId = table.Column<long>(type: "bigint", nullable: false),
                    GoodQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    DamagedQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    ShortQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    GoodSerials = table.Column<List<string>>(type: "text[]", nullable: false),
                    DamagedSerials = table.Column<List<string>>(type: "text[]", nullable: false),
                    ShortSerials = table.Column<List<string>>(type: "text[]", nullable: false),
                    Remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    ResolvedShortQuantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receipt_items", x => x.Id);
                    table.CheckConstraint("CK_receipt_items_Resolved", "\"ResolvedShortQuantity\" >= 0 AND \"ResolvedShortQuantity\" <= \"ShortQuantity\"");
                    table.ForeignKey(
                        name: "FK_receipt_items_receipts_ReceiptId",
                        column: x => x.ReceiptId,
                        principalTable: "receipts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_receipt_items_stock_transfer_items_TransferItemId",
                        column: x => x.TransferItemId,
                        principalTable: "stock_transfer_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "shortage_resolutions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false),
                    ReceiptItemId = table.Column<long>(type: "bigint", nullable: false),
                    Action = table.Column<int>(type: "integer", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    SerialNumbers = table.Column<List<string>>(type: "text[]", nullable: false),
                    Remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    ResolvedBy = table.Column<long>(type: "bigint", nullable: false),
                    ResolvedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_shortage_resolutions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_shortage_resolutions_receipt_items_ReceiptItemId",
                        column: x => x.ReceiptItemId,
                        principalTable: "receipt_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_damage_resolutions_LotId",
                table: "damage_resolutions",
                column: "LotId");

            migrationBuilder.CreateIndex(
                name: "IX_damage_resolutions_StoreId",
                table: "damage_resolutions",
                column: "StoreId");

            migrationBuilder.CreateIndex(
                name: "IX_receipt_items_ReceiptId",
                table: "receipt_items",
                column: "ReceiptId");

            migrationBuilder.CreateIndex(
                name: "IX_receipt_items_TransferItemId",
                table: "receipt_items",
                column: "TransferItemId");

            migrationBuilder.CreateIndex(
                name: "IX_receipts_ReceiptNo",
                table: "receipts",
                column: "ReceiptNo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_receipts_TransferId",
                table: "receipts",
                column: "TransferId");

            migrationBuilder.CreateIndex(
                name: "IX_shortage_resolutions_ReceiptItemId",
                table: "shortage_resolutions",
                column: "ReceiptItemId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_transfer_items_ItemId",
                table: "stock_transfer_items",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_transfer_items_LotId",
                table: "stock_transfer_items",
                column: "LotId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_transfer_items_TransferId_LotId",
                table: "stock_transfer_items",
                columns: new[] { "TransferId", "LotId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_transfers_FromStoreId",
                table: "stock_transfers",
                column: "FromStoreId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_transfers_RecipientDepartmentId",
                table: "stock_transfers",
                column: "RecipientDepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_transfers_RecipientUserId",
                table: "stock_transfers",
                column: "RecipientUserId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_transfers_ToStoreId",
                table: "stock_transfers",
                column: "ToStoreId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_transfers_Type_Status",
                table: "stock_transfers",
                columns: new[] { "Type", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_transfers_VoucherNo",
                table: "stock_transfers",
                column: "VoucherNo",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "damage_resolutions");

            migrationBuilder.DropTable(
                name: "shortage_resolutions");

            migrationBuilder.DropTable(
                name: "receipt_items");

            migrationBuilder.DropTable(
                name: "receipts");

            migrationBuilder.DropTable(
                name: "stock_transfer_items");

            migrationBuilder.DropTable(
                name: "stock_transfers");

            migrationBuilder.DropColumn(
                name: "Condition",
                table: "item_serials");
        }
    }
}
