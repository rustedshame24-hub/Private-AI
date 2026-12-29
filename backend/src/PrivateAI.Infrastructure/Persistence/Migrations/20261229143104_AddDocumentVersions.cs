using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivateAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDocumentVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "replaces_id",
                table: "knowledge_documents",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "version",
                table: "knowledge_documents",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateIndex(
                name: "ux_knowledge_documents_replaces_id",
                table: "knowledge_documents",
                column: "replaces_id",
                unique: true,
                filter: "status NOT IN ('Failed', 'Deleting')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_knowledge_documents_replaces_id",
                table: "knowledge_documents");

            migrationBuilder.DropColumn(
                name: "replaces_id",
                table: "knowledge_documents");

            migrationBuilder.DropColumn(
                name: "version",
                table: "knowledge_documents");
        }
    }
}
