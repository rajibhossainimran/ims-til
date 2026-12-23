using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PurchaseItemSupplier : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "SupplierId",
                table: "purchase_items",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_items_SupplierId",
                table: "purchase_items",
                column: "SupplierId");

            migrationBuilder.AddForeignKey(
                name: "FK_purchase_items_suppliers_SupplierId",
                table: "purchase_items",
                column: "SupplierId",
                principalTable: "suppliers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_purchase_items_suppliers_SupplierId",
                table: "purchase_items");

            migrationBuilder.DropIndex(
                name: "IX_purchase_items_SupplierId",
                table: "purchase_items");

            migrationBuilder.DropColumn(
                name: "SupplierId",
                table: "purchase_items");
        }
    }
}
