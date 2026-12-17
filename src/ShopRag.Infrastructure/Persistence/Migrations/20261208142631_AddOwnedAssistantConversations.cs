using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ShopRag.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOwnedAssistantConversations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ProductLinksJson",
                table: "ConversationMessages",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RequestId",
                table: "ConversationMessages",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AssistantConversations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerKey = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    ActiveReservationId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActiveRequestUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssistantConversations", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ConversationMessages_ConversationId_RequestId_Role",
                table: "ConversationMessages",
                columns: new[] { "ConversationId", "RequestId", "Role" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AssistantConversations_OwnerKey",
                table: "AssistantConversations",
                column: "OwnerKey",
                unique: true);

            // Legacy messages carry no evidence of ownership. Keep their rows without exposing them to public chat sessions.
            migrationBuilder.Sql("""
                INSERT INTO "AssistantConversations" ("Id", "OwnerKey")
                SELECT DISTINCT "ConversationId", 'legacy:' || "ConversationId"::text
                FROM "ConversationMessages"
                """);

            migrationBuilder.AddForeignKey(
                name: "FK_ConversationMessages_AssistantConversations_ConversationId",
                table: "ConversationMessages",
                column: "ConversationId",
                principalTable: "AssistantConversations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ConversationMessages_AssistantConversations_ConversationId",
                table: "ConversationMessages");

            migrationBuilder.DropTable(
                name: "AssistantConversations");

            migrationBuilder.DropIndex(
                name: "IX_ConversationMessages_ConversationId_RequestId_Role",
                table: "ConversationMessages");

            migrationBuilder.DropColumn(
                name: "ProductLinksJson",
                table: "ConversationMessages");

            migrationBuilder.DropColumn(
                name: "RequestId",
                table: "ConversationMessages");
        }
    }
}
