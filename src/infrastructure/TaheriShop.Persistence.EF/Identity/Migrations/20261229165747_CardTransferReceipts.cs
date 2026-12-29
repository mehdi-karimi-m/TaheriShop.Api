using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaheriShop.Persistence.EF.Identity.Migrations
{
    /// <inheritdoc />
    public partial class CardTransferReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ReceivingCards",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Number = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Holder = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Bank = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Version = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReceivingCards", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CardTransferReceipts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustomerId = table.Column<long>(type: "bigint", nullable: false),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DestinationNumber = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    DestinationHolder = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    DestinationBank = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Target = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    InvoiceId = table.Column<long>(type: "bigint", nullable: true),
                    PlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DueId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Amount = table.Column<decimal>(type: "decimal(28,8)", precision: 28, scale: 8, nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    SubmittedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    TransferKey = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    ImageHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Notes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    ConfirmedTransferKey = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: true),
                    ConfirmedImageHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    DocumentId = table.Column<long>(type: "bigint", nullable: true),
                    ReviewedBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReviewReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Version = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardTransferReceipts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CardTransferReceipts_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CardTransferReceipts_FinancialDocuments_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "FinancialDocuments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CardTransferReceipts_ReceivingCards_CardId",
                        column: x => x.CardId,
                        principalTable: "ReceivingCards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReceiptEvidence",
                columns: table => new
                {
                    ReceiptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Bytes = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReceiptEvidence", x => x.ReceiptId);
                    table.ForeignKey(
                        name: "FK_ReceiptEvidence_CardTransferReceipts_ReceiptId",
                        column: x => x.ReceiptId,
                        principalTable: "CardTransferReceipts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CardTransferReceipts_CardId",
                table: "CardTransferReceipts",
                column: "CardId");

            migrationBuilder.CreateIndex(
                name: "IX_CardTransferReceipts_ConfirmedImageHash",
                table: "CardTransferReceipts",
                column: "ConfirmedImageHash",
                unique: true,
                filter: "[ConfirmedImageHash] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CardTransferReceipts_ConfirmedTransferKey",
                table: "CardTransferReceipts",
                column: "ConfirmedTransferKey",
                unique: true,
                filter: "[ConfirmedTransferKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_CardTransferReceipts_CustomerId",
                table: "CardTransferReceipts",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_CardTransferReceipts_DocumentId",
                table: "CardTransferReceipts",
                column: "DocumentId");

            migrationBuilder.CreateIndex(
                name: "IX_CardTransferReceipts_Status_SubmittedAtUtc",
                table: "CardTransferReceipts",
                columns: new[] { "Status", "SubmittedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ReceivingCards_Number",
                table: "ReceivingCards",
                column: "Number",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReceiptEvidence");

            migrationBuilder.DropTable(
                name: "CardTransferReceipts");

            migrationBuilder.DropTable(
                name: "ReceivingCards");
        }
    }
}
