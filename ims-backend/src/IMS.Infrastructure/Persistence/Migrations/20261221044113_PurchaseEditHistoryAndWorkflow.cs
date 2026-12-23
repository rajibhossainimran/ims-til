using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PurchaseEditHistoryAndWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DispatchedAt",
                table: "purchases",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DispatchedBy",
                table: "purchases",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "EditCount",
                table: "purchases",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReceivedAt",
                table: "purchases",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ReceivedBy",
                table: "purchases",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "application_settings",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false),
                    Key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Value = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_application_settings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "purchase_edit_histories",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false),
                    PurchaseId = table.Column<long>(type: "bigint", nullable: false),
                    FieldName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    PreviousValue = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    UpdatedValue = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    EditedBy = table.Column<long>(type: "bigint", nullable: false),
                    EditedByName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    EditedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_edit_histories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_purchase_edit_histories_purchases_PurchaseId",
                        column: x => x.PurchaseId,
                        principalTable: "purchases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_application_settings_Key",
                table: "application_settings",
                column: "Key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_edit_histories_PurchaseId",
                table: "purchase_edit_histories",
                column: "PurchaseId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "application_settings");

            migrationBuilder.DropTable(
                name: "purchase_edit_histories");

            migrationBuilder.DropColumn(
                name: "DispatchedAt",
                table: "purchases");

            migrationBuilder.DropColumn(
                name: "DispatchedBy",
                table: "purchases");

            migrationBuilder.DropColumn(
                name: "EditCount",
                table: "purchases");

            migrationBuilder.DropColumn(
                name: "ReceivedAt",
                table: "purchases");

            migrationBuilder.DropColumn(
                name: "ReceivedBy",
                table: "purchases");
        }
    }
}
