using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OidcIdp.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRequireConsentToClients : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "require_consent",
                table: "clients",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "require_consent",
                table: "clients");
        }
    }
}
