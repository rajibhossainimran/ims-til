using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase7IssueLineApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "ApproverId",
                table: "stock_transfers",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Approval",
                table: "stock_transfer_items",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "approval_approvers",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false),
                    DocumentType = table.Column<int>(type: "integer", nullable: false),
                    UserId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_approval_approvers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_approval_approvers_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_stock_transfers_ApproverId",
                table: "stock_transfers",
                column: "ApproverId");

            migrationBuilder.CreateIndex(
                name: "IX_approval_approvers_DocumentType_UserId",
                table: "approval_approvers",
                columns: new[] { "DocumentType", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_approval_approvers_UserId",
                table: "approval_approvers",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_stock_transfers_users_ApproverId",
                table: "stock_transfers",
                column: "ApproverId",
                principalTable: "users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_stock_transfers_users_ApproverId",
                table: "stock_transfers");

            migrationBuilder.DropTable(
                name: "approval_approvers");

            migrationBuilder.DropIndex(
                name: "IX_stock_transfers_ApproverId",
                table: "stock_transfers");

            migrationBuilder.DropColumn(
                name: "ApproverId",
                table: "stock_transfers");

            migrationBuilder.DropColumn(
                name: "Approval",
                table: "stock_transfer_items");
        }
    }
}
