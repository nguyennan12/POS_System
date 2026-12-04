using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace POS.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddSePayBankTransferInbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_payments_method",
                table: "payments");

            migrationBuilder.CreateTable(
                name: "sepay_bank_transactions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    delivery_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    bank_reference = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    gateway = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    account_no = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    sub_account = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    content = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    payment_code = table.Column<string>(type: "character varying(25)", maxLength: 25, nullable: true),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    incoming = table.Column<bool>(type: "boolean", nullable: false),
                    occurred_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    received_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    retry_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    reason = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    store_id = table.Column<Guid>(type: "uuid", nullable: true),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sepay_bank_transactions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "sepay_reconciliation_checkpoints",
                columns: table => new
                {
                    mode = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    through = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sepay_reconciliation_checkpoints", x => x.mode);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_payments_method",
                table: "payments",
                sql: "method IN ('Cash','MoMo','VietQR','BankTransfer','Card','Points')");

            migrationBuilder.CreateIndex(
                name: "IX_sepay_bank_transactions_mode_delivery_id",
                table: "sepay_bank_transactions",
                columns: new[] { "mode", "delivery_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_sepay_bank_transactions_mode_gateway_account_no_bank_refere~",
                table: "sepay_bank_transactions",
                columns: new[] { "mode", "gateway", "account_no", "bank_reference" },
                unique: true,
                filter: "bank_reference <> ''");

            migrationBuilder.CreateIndex(
                name: "IX_sepay_bank_transactions_status_retry_at",
                table: "sepay_bank_transactions",
                columns: new[] { "status", "retry_at" });

            migrationBuilder.CreateIndex(
                name: "IX_sepay_bank_transactions_store_id_received_at",
                table: "sepay_bank_transactions",
                columns: new[] { "store_id", "received_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Bank receipts are financial records. Roll back application/configuration only.
            throw new NotSupportedException("SePay financial data must be retained. Disable new bank transfers and use a forward migration.");
        }
    }
}
