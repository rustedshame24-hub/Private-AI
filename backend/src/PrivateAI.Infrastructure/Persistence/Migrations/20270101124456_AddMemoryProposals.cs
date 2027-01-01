using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivateAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMemoryProposals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "memory_proposals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    conversation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reply_id = table.Column<Guid>(type: "uuid", nullable: false),
                    text = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    vector = table.Column<float[]>(type: "real[]", nullable: true),
                    vector_recipe = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_memory_proposals", x => x.id);
                    table.ForeignKey(
                        name: "FK_memory_proposals_conversations_conversation_id",
                        column: x => x.conversation_id,
                        principalTable: "conversations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_memory_proposals_conversation_id",
                table: "memory_proposals",
                column: "conversation_id");

            migrationBuilder.CreateIndex(
                name: "ix_memory_proposals_reply_id",
                table: "memory_proposals",
                column: "reply_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_memory_proposals_tenant_id_owner_id",
                table: "memory_proposals",
                columns: new[] { "tenant_id", "owner_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "memory_proposals");
        }
    }
}
