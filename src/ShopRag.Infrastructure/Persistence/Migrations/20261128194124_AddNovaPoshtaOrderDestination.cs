using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShopRag.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddNovaPoshtaOrderDestination : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "NovaPoshtaCityName",
                table: "Orders",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NovaPoshtaCityRef",
                table: "Orders",
                type: "character varying(36)",
                maxLength: 36,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NovaPoshtaWarehouseName",
                table: "Orders",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NovaPoshtaWarehouseRef",
                table: "Orders",
                type: "character varying(36)",
                maxLength: 36,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NovaPoshtaCityName",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "NovaPoshtaCityRef",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "NovaPoshtaWarehouseName",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "NovaPoshtaWarehouseRef",
                table: "Orders");
        }
    }
}
