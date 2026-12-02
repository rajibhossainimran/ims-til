using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase8StockReturns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "stock_returns",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false),
                    ReturnNo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    StoreId = table.Column<long>(type: "bigint", nullable: false),
                    Source = table.Column<int>(type: "integer", nullable: false),
                    SourceStoreId = table.Column<long>(type: "bigint", nullable: true),
                    SourceUserId = table.Column<long>(type: "bigint", nullable: true),
                    SourceDepartmentId = table.Column<long>(type: "bigint", nullable: true),
                    SourceName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_returns", x => x.Id);
                    table.CheckConstraint("CK_stock_returns_Source", "(\"Source\" = 1 AND num_nonnulls(\"SourceStoreId\") = 1 AND num_nonnulls(\"SourceUserId\", \"SourceDepartmentId\", \"SourceName\") = 0) OR (\"Source\" = 2 AND num_nonnulls(\"SourceUserId\") = 1 AND num_nonnulls(\"SourceStoreId\", \"SourceDepartmentId\", \"SourceName\") = 0) OR (\"Source\" = 3 AND num_nonnulls(\"SourceDepartmentId\") = 1 AND num_nonnulls(\"SourceStoreId\", \"SourceUserId\", \"SourceName\") = 0) OR (\"Source\" = 4 AND num_nonnulls(\"SourceName\") = 1 AND num_nonnulls(\"SourceStoreId\", \"SourceUserId\", \"SourceDepartmentId\") = 0)");
                    table.ForeignKey(
                        name: "FK_stock_returns_departments_SourceDepartmentId",
                        column: x => x.SourceDepartmentId,
                        principalTable: "departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_returns_stores_SourceStoreId",
                        column: x => x.SourceStoreId,
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_returns_stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_returns_users_SourceUserId",
                        column: x => x.SourceUserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_return_items",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false),
                    ReturnId = table.Column<long>(type: "bigint", nullable: false),
                    ItemId = table.Column<long>(type: "bigint", nullable: false),
                    LotId = table.Column<long>(type: "bigint", nullable: false),
                    Quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    Condition = table.Column<int>(type: "integer", nullable: false),
                    SerialNumbers = table.Column<List<string>>(type: "text[]", nullable: false),
                    Remarks = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_return_items", x => x.Id);
                    table.CheckConstraint("CK_stock_return_items_Quantity", "\"Quantity\" > 0");
                    table.ForeignKey(
                        name: "FK_stock_return_items_items_ItemId",
                        column: x => x.ItemId,
                        principalTable: "items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_return_items_stock_lots_LotId",
                        column: x => x.LotId,
                        principalTable: "stock_lots",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_return_items_stock_returns_ReturnId",
                        column: x => x.ReturnId,
                        principalTable: "stock_returns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_stock_return_items_ItemId",
                table: "stock_return_items",
                column: "ItemId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_return_items_LotId",
                table: "stock_return_items",
                column: "LotId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_return_items_ReturnId_LotId_Condition",
                table: "stock_return_items",
                columns: new[] { "ReturnId", "LotId", "Condition" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_returns_ReturnNo",
                table: "stock_returns",
                column: "ReturnNo",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_returns_SourceDepartmentId",
                table: "stock_returns",
                column: "SourceDepartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_returns_SourceStoreId",
                table: "stock_returns",
                column: "SourceStoreId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_returns_SourceUserId",
                table: "stock_returns",
                column: "SourceUserId");

            migrationBuilder.CreateIndex(
                name: "IX_stock_returns_StoreId_CreatedAt",
                table: "stock_returns",
                columns: new[] { "StoreId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "stock_return_items");

            migrationBuilder.DropTable(
                name: "stock_returns");
        }
    }
}
