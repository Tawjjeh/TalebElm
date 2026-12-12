using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TalebElm.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddResourceUrlOrCitationCheckConstraint : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "CK_Resources_UrlOrCitation_NotEmpty",
                table: "Resources",
                sql: "(Url IS NOT NULL AND length(trim(Url)) > 0) OR (Citation IS NOT NULL AND length(trim(Citation)) > 0)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Resources_UrlOrCitation_NotEmpty",
                table: "Resources");
        }
    }
}
