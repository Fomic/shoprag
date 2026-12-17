using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShopRag.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddConversationMessages : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ConversationMessages",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ConversationId = table.Column<Guid>(type: "uuid", nullable: false),
                Role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Content = table.Column<string>(type: "character varying(12000)", maxLength: 12000, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_ConversationMessages", x => x.Id));

        migrationBuilder.CreateIndex("IX_ConversationMessages_ConversationId_CreatedAt", "ConversationMessages", new[] { "ConversationId", "CreatedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable(name: "ConversationMessages");
}
