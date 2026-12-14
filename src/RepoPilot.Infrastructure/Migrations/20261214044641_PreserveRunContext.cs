using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RepoPilot.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PreserveRunContext : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BaselineExcerpts",
                table: "runs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ContextCharactersUsed",
                table: "runs",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BaselineExcerpts",
                table: "runs");

            migrationBuilder.DropColumn(
                name: "ContextCharactersUsed",
                table: "runs");
        }
    }
}
