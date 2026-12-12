using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace POS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInventoryCountRevision : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "system_revision",
                table: "stock_take_items",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "revision",
                table: "stock_entries",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "system_revision",
                table: "stock_take_items");

            migrationBuilder.DropColumn(
                name: "revision",
                table: "stock_entries");
        }
    }
}
