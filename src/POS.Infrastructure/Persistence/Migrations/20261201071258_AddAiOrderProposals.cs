using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace POS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAiOrderProposals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ai_order_proposals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false),
                    store_id = table.Column<Guid>(type: "uuid", nullable: false),
                    shift_id = table.Column<Guid>(type: "uuid", nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    revision = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    confirmed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    committed_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    preview_subtotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    preview_discount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    preview_tax = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    preview_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_order_proposals", x => x.id);
                    table.ForeignKey(
                        name: "FK_ai_order_proposals_orders_committed_order_id",
                        column: x => x.committed_order_id,
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ai_order_proposal_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    proposal_id = table.Column<Guid>(type: "uuid", nullable: false),
                    original_query = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    requested_qty = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    resolved_sku_id = table.Column<Guid>(type: "uuid", nullable: true),
                    resolution = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    product_name_snapshot = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    sku_code_snapshot = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    unit_price_snapshot = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    qty_on_hand_snapshot = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true),
                    selected_by_user = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ai_order_proposal_items", x => x.id);
                    table.ForeignKey(
                        name: "FK_ai_order_proposal_items_ai_order_proposals_proposal_id",
                        column: x => x.proposal_id,
                        principalTable: "ai_order_proposals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ai_order_proposal_items_proposal_id_resolved_sku_id",
                table: "ai_order_proposal_items",
                columns: new[] { "proposal_id", "resolved_sku_id" });

            migrationBuilder.CreateIndex(
                name: "IX_ai_order_proposals_committed_order_id",
                table: "ai_order_proposals",
                column: "committed_order_id",
                unique: true,
                filter: "committed_order_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ai_order_proposals_employee_id_status_created_at",
                table: "ai_order_proposals",
                columns: new[] { "employee_id", "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_ai_order_proposals_store_id_status_expires_at",
                table: "ai_order_proposals",
                columns: new[] { "store_id", "status", "expires_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ai_order_proposal_items");

            migrationBuilder.DropTable(
                name: "ai_order_proposals");
        }
    }
}
