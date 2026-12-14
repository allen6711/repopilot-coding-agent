using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RepoPilot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class EvaluationChatModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ChatModelId",
                table: "evaluation_runs",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ChatModelId",
                table: "evaluation_runs");
        }
    }
}
