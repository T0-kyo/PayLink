using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace PayLink.Host.Migrations
{
    /// <inheritdoc />
    public partial class AddBillerCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "billers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ApiVersion = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    MinAmount = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    MaxAmount = table.Column<decimal>(type: "numeric(14,2)", nullable: false),
                    RequiredFieldsJson = table.Column<string>(type: "jsonb", nullable: false),
                    SupportsInquiry = table.Column<bool>(type: "boolean", nullable: false),
                    SupportsReconciliation = table.Column<bool>(type: "boolean", nullable: false),
                    Active = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_billers", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "billers",
                columns: new[] { "Id", "Active", "ApiVersion", "Code", "CreatedAt", "MaxAmount", "MinAmount", "Name", "RequiredFieldsJson", "SupportsInquiry", "SupportsReconciliation", "UpdatedAt" },
                values: new object[,]
                {
                    { new Guid("11111111-1111-1111-1111-111111111111"), true, "v1", "ELECTRO", new DateTime(2026, 12, 1, 0, 0, 0, 0, DateTimeKind.Utc), 10000m, 5m, "Electricity", "[{\"name\":\"meterNumber\",\"label\":\"Meter Number\",\"required\":true}]", true, true, null },
                    { new Guid("22222222-2222-2222-2222-222222222222"), true, "v1", "AQUA", new DateTime(2026, 12, 1, 0, 0, 0, 0, DateTimeKind.Utc), 10000m, 5m, "Water", "[{\"name\":\"meterNumber\",\"label\":\"Meter Number\",\"required\":true}]", true, false, null },
                    { new Guid("33333333-3333-3333-3333-333333333333"), true, "v1", "TOPUP", new DateTime(2026, 12, 1, 0, 0, 0, 0, DateTimeKind.Utc), 10000m, 5m, "Mobile top-up", "[{\"name\":\"phoneNumber\",\"label\":\"Phone Number\",\"required\":true}]", false, false, null },
                    { new Guid("44444444-4444-4444-4444-444444444444"), true, "v1", "NETCO", new DateTime(2026, 12, 1, 0, 0, 0, 0, DateTimeKind.Utc), 10000m, 5m, "Internet", "[{\"name\":\"accountNumber\",\"label\":\"Account Number\",\"required\":true}]", false, true, null }
                });

            migrationBuilder.CreateIndex(
                name: "IX_billers_Code",
                table: "billers",
                column: "Code",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "billers");
        }
    }
}
