using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivateAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    /// <remarks>
    /// An answer source becomes one id: "Attendance" is now "attendance", and "Connector" with its connector in a second
    /// column is now that connector's id. The built-in ids are repeated here because a migration must never change.
    /// </remarks>
    public partial class AnswerSourceId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "answer_source",
                table: "messages",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(16)",
                oldMaxLength: 16,
                oldNullable: true);

            migrationBuilder.Sql("""
                UPDATE messages SET answer_source = coalesce(answer_connector, lower(answer_source))
                WHERE answer_source IS NOT NULL;
                """);

            migrationBuilder.DropColumn(
                name: "answer_connector",
                table: "messages");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "answer_connector",
                table: "messages",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE messages SET
                    answer_connector = CASE WHEN answer_source IN ('chat', 'documents', 'attendance', 'employees') THEN NULL ELSE answer_source END,
                    answer_source = CASE WHEN answer_source IN ('chat', 'documents', 'attendance', 'employees') THEN initcap(answer_source) ELSE 'Connector' END
                WHERE answer_source IS NOT NULL;
                """);

            migrationBuilder.AlterColumn<string>(
                name: "answer_source",
                table: "messages",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);
        }
    }
}
