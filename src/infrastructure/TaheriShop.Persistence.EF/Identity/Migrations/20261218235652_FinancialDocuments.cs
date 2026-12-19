using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaheriShop.Persistence.EF.Identity.Migrations
{
    /// <inheritdoc />
    public partial class FinancialDocuments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FinancialDocuments",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CustomerId = table.Column<long>(type: "bigint", nullable: false),
                    AccountId = table.Column<long>(type: "bigint", nullable: false),
                    TransactionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    SignedAmount = table.Column<decimal>(type: "decimal(28,8)", precision: 28, scale: 8, nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RecordedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    SnapshotJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ReversesDocumentId = table.Column<long>(type: "bigint", nullable: true),
                    ReplacesDocumentId = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancialDocuments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FinancialDocuments_AccountTransactions_AccountId_TransactionId",
                        columns: x => new { x.AccountId, x.TransactionId },
                        principalTable: "AccountTransactions",
                        principalColumns: new[] { "AccountId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancialDocuments_AspNetUsers_ActorId",
                        column: x => x.ActorId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancialDocuments_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancialDocuments_FinancialDocuments_ReplacesDocumentId",
                        column: x => x.ReplacesDocumentId,
                        principalTable: "FinancialDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FinancialDocuments_FinancialDocuments_ReversesDocumentId",
                        column: x => x.ReversesDocumentId,
                        principalTable: "FinancialDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PaymentAllocations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaymentDocumentId = table.Column<long>(type: "bigint", nullable: false),
                    InvoiceDocumentId = table.Column<long>(type: "bigint", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(28,8)", precision: 28, scale: 8, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentAllocations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PaymentAllocations_FinancialDocuments_InvoiceDocumentId",
                        column: x => x.InvoiceDocumentId,
                        principalTable: "FinancialDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PaymentAllocations_FinancialDocuments_PaymentDocumentId",
                        column: x => x.PaymentDocumentId,
                        principalTable: "FinancialDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AllocationReleases",
                columns: table => new
                {
                    AllocationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReversalDocumentId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AllocationReleases", x => x.AllocationId);
                    table.ForeignKey(
                        name: "FK_AllocationReleases_FinancialDocuments_ReversalDocumentId",
                        column: x => x.ReversalDocumentId,
                        principalTable: "FinancialDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AllocationReleases_PaymentAllocations_AllocationId",
                        column: x => x.AllocationId,
                        principalTable: "PaymentAllocations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AllocationReleases_ReversalDocumentId",
                table: "AllocationReleases",
                column: "ReversalDocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialDocuments_AccountId_TransactionId",
                table: "FinancialDocuments",
                columns: new[] { "AccountId", "TransactionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancialDocuments_ActorId",
                table: "FinancialDocuments",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialDocuments_CustomerId_Id",
                table: "FinancialDocuments",
                columns: new[] { "CustomerId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_FinancialDocuments_OperationId",
                table: "FinancialDocuments",
                column: "OperationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancialDocuments_ReplacesDocumentId",
                table: "FinancialDocuments",
                column: "ReplacesDocumentId",
                unique: true,
                filter: "[ReplacesDocumentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialDocuments_ReversesDocumentId",
                table: "FinancialDocuments",
                column: "ReversesDocumentId",
                unique: true,
                filter: "[ReversesDocumentId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAllocations_InvoiceDocumentId",
                table: "PaymentAllocations",
                column: "InvoiceDocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAllocations_PaymentDocumentId",
                table: "PaymentAllocations",
                column: "PaymentDocumentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [FinancialDocuments]) OR EXISTS (SELECT 1 FROM [PaymentAllocations]) OR EXISTS (SELECT 1 FROM [AllocationReleases])
                    THROW 51004, 'Financial rollback would delete posted history. Restore a verified backup instead.', 1;
                """);
            migrationBuilder.DropTable(
                name: "AllocationReleases");

            migrationBuilder.DropTable(
                name: "PaymentAllocations");

            migrationBuilder.DropTable(
                name: "FinancialDocuments");
        }
    }
}
