using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ShopRag.Infrastructure.Persistence;

#nullable disable

namespace ShopRag.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ShopDbContext))]
[Migration("20261126110000_AddProductReviews")]
public partial class AddProductReviews : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ProductReviews",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                CustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                Rating = table.Column<int>(type: "integer", nullable: false),
                Comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ProductReviews", review => review.Id);
                table.CheckConstraint("CK_ProductReviews_Rating", "\"Rating\" >= 1 AND \"Rating\" <= 5");
                table.ForeignKey("FK_ProductReviews_Customers_CustomerId", review => review.CustomerId,
                    "Customers", "Id", onDelete: ReferentialAction.Cascade);
                table.ForeignKey("FK_ProductReviews_Orders_OrderId", review => review.OrderId,
                    "Orders", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_ProductReviews_Products_ProductId", review => review.ProductId,
                    "Products", "Id", onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ProductReviews_CustomerId_ProductId",
            table: "ProductReviews",
            columns: new[] { "CustomerId", "ProductId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ProductReviews_OrderId",
            table: "ProductReviews",
            column: "OrderId");

        migrationBuilder.CreateIndex(
            name: "IX_ProductReviews_ProductId_CreatedAt",
            table: "ProductReviews",
            columns: new[] { "ProductId", "CreatedAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable(name: "ProductReviews");
}
