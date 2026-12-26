using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivateAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    /// <remarks>
    /// Existing conversations and documents go to the built-in user and tenant (DefaultIdentity, repeated here because
    /// a migration must never change). The columns then lose their default, so a row without an owner is refused.
    /// </remarks>
    public partial class AddOwnerAndTenant : Migration
    {
        private static readonly Guid BuiltInUser = new("00000000-0000-0000-0000-000000000001");

        private static readonly Guid BuiltInTenant = new("00000000-0000-0000-0000-000000000002");

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_knowledge_documents_uploaded_at",
                table: "knowledge_documents");

            migrationBuilder.DropIndex(
                name: "ux_knowledge_documents_content_hash",
                table: "knowledge_documents");

            migrationBuilder.DropIndex(
                name: "ix_conversations_updated_at",
                table: "conversations");

            migrationBuilder.AddColumn<Guid>(
                name: "owner_id",
                table: "knowledge_documents",
                type: "uuid",
                nullable: false,
                defaultValue: BuiltInUser);

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                table: "knowledge_documents",
                type: "uuid",
                nullable: false,
                defaultValue: BuiltInTenant);

            migrationBuilder.AddColumn<Guid>(
                name: "owner_id",
                table: "conversations",
                type: "uuid",
                nullable: false,
                defaultValue: BuiltInUser);

            migrationBuilder.AddColumn<Guid>(
                name: "tenant_id",
                table: "conversations",
                type: "uuid",
                nullable: false,
                defaultValue: BuiltInTenant);

            migrationBuilder.Sql(
                """
                ALTER TABLE knowledge_documents ALTER COLUMN owner_id DROP DEFAULT, ALTER COLUMN tenant_id DROP DEFAULT;
                ALTER TABLE conversations ALTER COLUMN owner_id DROP DEFAULT, ALTER COLUMN tenant_id DROP DEFAULT;
                """);

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_documents_tenant_uploaded_at",
                table: "knowledge_documents",
                columns: new[] { "tenant_id", "uploaded_at" });

            migrationBuilder.CreateIndex(
                name: "ux_knowledge_documents_tenant_content_hash",
                table: "knowledge_documents",
                columns: new[] { "tenant_id", "content_hash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_conversations_tenant_owner_updated_at",
                table: "conversations",
                columns: new[] { "tenant_id", "owner_id", "updated_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_knowledge_documents_tenant_uploaded_at",
                table: "knowledge_documents");

            migrationBuilder.DropIndex(
                name: "ux_knowledge_documents_tenant_content_hash",
                table: "knowledge_documents");

            migrationBuilder.DropIndex(
                name: "ix_conversations_tenant_owner_updated_at",
                table: "conversations");

            migrationBuilder.DropColumn(
                name: "owner_id",
                table: "knowledge_documents");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                table: "knowledge_documents");

            migrationBuilder.DropColumn(
                name: "owner_id",
                table: "conversations");

            migrationBuilder.DropColumn(
                name: "tenant_id",
                table: "conversations");

            migrationBuilder.CreateIndex(
                name: "ix_knowledge_documents_uploaded_at",
                table: "knowledge_documents",
                column: "uploaded_at");

            migrationBuilder.CreateIndex(
                name: "ux_knowledge_documents_content_hash",
                table: "knowledge_documents",
                column: "content_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_conversations_updated_at",
                table: "conversations",
                column: "updated_at");
        }
    }
}
