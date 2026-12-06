using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IMS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase9ZonesProjects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "ParentStoreId",
                table: "stores",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ProjectStoreId",
                table: "purchases",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "project_members",
                columns: table => new
                {
                    StoreId = table.Column<long>(type: "bigint", nullable: false),
                    UserId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_project_members", x => new { x.StoreId, x.UserId });
                    table.ForeignKey(
                        name: "FK_project_members_stores_StoreId",
                        column: x => x.StoreId,
                        principalTable: "stores",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_project_members_users_UserId",
                        column: x => x.UserId,
                        principalTable: "users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_stores_ParentStoreId",
                table: "stores",
                column: "ParentStoreId");

            migrationBuilder.CreateIndex(
                name: "IX_purchases_ProjectStoreId",
                table: "purchases",
                column: "ProjectStoreId");

            migrationBuilder.CreateIndex(
                name: "IX_project_members_UserId",
                table: "project_members",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_purchases_stores_ProjectStoreId",
                table: "purchases",
                column: "ProjectStoreId",
                principalTable: "stores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_stores_stores_ParentStoreId",
                table: "stores",
                column: "ParentStoreId",
                principalTable: "stores",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_purchases_stores_ProjectStoreId",
                table: "purchases");

            migrationBuilder.DropForeignKey(
                name: "FK_stores_stores_ParentStoreId",
                table: "stores");

            migrationBuilder.DropTable(
                name: "project_members");

            migrationBuilder.DropIndex(
                name: "IX_stores_ParentStoreId",
                table: "stores");

            migrationBuilder.DropIndex(
                name: "IX_purchases_ProjectStoreId",
                table: "purchases");

            migrationBuilder.DropColumn(
                name: "ParentStoreId",
                table: "stores");

            migrationBuilder.DropColumn(
                name: "ProjectStoreId",
                table: "purchases");
        }
    }
}
