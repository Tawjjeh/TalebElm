using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TalebElm.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class UpdateModuleProblemConfigurations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ModuleProblem_Modules_ModuleId",
                table: "ModuleProblem");

            migrationBuilder.AddForeignKey(
                name: "FK_ModuleProblem_Modules_ModuleId",
                table: "ModuleProblem",
                column: "ModuleId",
                principalTable: "Modules",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ModuleProblem_Modules_ModuleId",
                table: "ModuleProblem");

            migrationBuilder.AddForeignKey(
                name: "FK_ModuleProblem_Modules_ModuleId",
                table: "ModuleProblem",
                column: "ModuleId",
                principalTable: "Modules",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
