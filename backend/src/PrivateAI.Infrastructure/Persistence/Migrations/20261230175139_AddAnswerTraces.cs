using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PrivateAI.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAnswerTraces : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "answer_traces",
                columns: table => new
                {
                    question_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reply_id = table.Column<Guid>(type: "uuid", nullable: true),
                    trace_id = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    duration = table.Column<TimeSpan>(type: "interval", nullable: false),
                    outcome = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    failure = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    problems = table.Column<string[]>(type: "text[]", nullable: false),
                    message_kind = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    chosen_by = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    hint_failure = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    model = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    temperature = table.Column<double>(type: "double precision", nullable: true),
                    steps = table.Column<string>(type: "jsonb", nullable: false),
                    refused_rewrites = table.Column<string>(type: "jsonb", nullable: false),
                    build = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    configuration_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    configuration_fingerprint = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    prompt_version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_answer_traces", x => x.question_id);
                    table.ForeignKey(
                        name: "FK_answer_traces_messages_question_id",
                        column: x => x.question_id,
                        principalTable: "messages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_answer_traces_messages_reply_id",
                        column: x => x.reply_id,
                        principalTable: "messages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_answer_traces_trace_id",
                table: "answer_traces",
                column: "trace_id");

            migrationBuilder.CreateIndex(
                name: "ux_answer_traces_reply_id",
                table: "answer_traces",
                column: "reply_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "answer_traces");
        }
    }
}
