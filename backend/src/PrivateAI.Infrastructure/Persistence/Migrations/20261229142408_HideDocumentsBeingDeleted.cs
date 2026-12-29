using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivateAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HideDocumentsBeingDeleted : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_knowledge_documents_tenant_content_hash",
                table: "knowledge_documents");

            migrationBuilder.CreateIndex(
                name: "ux_knowledge_documents_tenant_content_hash",
                table: "knowledge_documents",
                columns: new[] { "tenant_id", "content_hash" },
                unique: true,
                filter: "status <> 'Deleting'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_knowledge_documents_tenant_content_hash",
                table: "knowledge_documents");

            migrationBuilder.CreateIndex(
                name: "ux_knowledge_documents_tenant_content_hash",
                table: "knowledge_documents",
                columns: new[] { "tenant_id", "content_hash" },
                unique: true);
        }
    }
}
