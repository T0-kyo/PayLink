using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PayLink.Host.Migrations
{
    /// <inheritdoc />
    public partial class AddBillerReferenceToPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BillerReference",
                table: "payments",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_payments_BillerReference",
                table: "payments",
                column: "BillerReference");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_payments_BillerReference",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "BillerReference",
                table: "payments");
        }
    }
}
