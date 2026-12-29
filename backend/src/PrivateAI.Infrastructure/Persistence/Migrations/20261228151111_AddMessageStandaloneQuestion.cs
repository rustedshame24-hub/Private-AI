using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivateAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMessageStandaloneQuestion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "standalone_question",
                table: "messages",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "standalone_question",
                table: "messages");
        }
    }
}
