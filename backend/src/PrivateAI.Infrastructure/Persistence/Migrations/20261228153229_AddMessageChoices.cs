using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivateAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMessageChoices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "choices",
                table: "messages",
                type: "jsonb",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "choices",
                table: "messages");
        }
    }
}
