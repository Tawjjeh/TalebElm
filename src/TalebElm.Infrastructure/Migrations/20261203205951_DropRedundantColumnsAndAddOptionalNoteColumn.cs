using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TalebElm.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class DropRedundantColumnsAndAddOptionalNoteColumn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ModuleProblem_GitHubTask_GitHubTaskId",
                table: "ModuleProblem");

            migrationBuilder.DropForeignKey(
                name: "FK_ModuleProblem_Modules_ModuleId",
                table: "ModuleProblem");

            migrationBuilder.DropForeignKey(
                name: "FK_UserProblemCompletions_ModuleProblem_ModuleProblemId_ModuleId",
                table: "UserProblemCompletions");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_ModuleProblem_Id_ModuleId",
                table: "ModuleProblem");

            migrationBuilder.DropPrimaryKey(
                name: "PK_ModuleProblem",
                table: "ModuleProblem");

            migrationBuilder.RenameTable(
                name: "ModuleProblem",
                newName: "ModuleProblems");

            migrationBuilder.RenameIndex(
                name: "IX_ModuleProblem_ModuleId_Order",
                table: "ModuleProblems",
                newName: "IX_ModuleProblems_ModuleId_Order");

            migrationBuilder.RenameIndex(
                name: "IX_ModuleProblem_GitHubTaskId",
                table: "ModuleProblems",
                newName: "IX_ModuleProblems_GitHubTaskId");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_ModuleProblems_Id_ModuleId",
                table: "ModuleProblems",
                columns: new[] { "Id", "ModuleId" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_ModuleProblems",
                table: "ModuleProblems",
                column: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_ModuleProblems_GitHubTask_GitHubTaskId",
                table: "ModuleProblems",
                column: "GitHubTaskId",
                principalTable: "GitHubTask",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ModuleProblems_Modules_ModuleId",
                table: "ModuleProblems",
                column: "ModuleId",
                principalTable: "Modules",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_UserProblemCompletions_ModuleProblems_ModuleProblemId_ModuleId",
                table: "UserProblemCompletions",
                columns: new[] { "ModuleProblemId", "ModuleId" },
                principalTable: "ModuleProblems",
                principalColumns: new[] { "Id", "ModuleId" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ModuleProblems_GitHubTask_GitHubTaskId",
                table: "ModuleProblems");

            migrationBuilder.DropForeignKey(
                name: "FK_ModuleProblems_Modules_ModuleId",
                table: "ModuleProblems");

            migrationBuilder.DropForeignKey(
                name: "FK_UserProblemCompletions_ModuleProblems_ModuleProblemId_ModuleId",
                table: "UserProblemCompletions");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_ModuleProblems_Id_ModuleId",
                table: "ModuleProblems");

            migrationBuilder.DropPrimaryKey(
                name: "PK_ModuleProblems",
                table: "ModuleProblems");

            migrationBuilder.RenameTable(
                name: "ModuleProblems",
                newName: "ModuleProblem");

            migrationBuilder.RenameIndex(
                name: "IX_ModuleProblems_ModuleId_Order",
                table: "ModuleProblem",
                newName: "IX_ModuleProblem_ModuleId_Order");

            migrationBuilder.RenameIndex(
                name: "IX_ModuleProblems_GitHubTaskId",
                table: "ModuleProblem",
                newName: "IX_ModuleProblem_GitHubTaskId");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_ModuleProblem_Id_ModuleId",
                table: "ModuleProblem",
                columns: new[] { "Id", "ModuleId" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_ModuleProblem",
                table: "ModuleProblem",
                column: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_ModuleProblem_GitHubTask_GitHubTaskId",
                table: "ModuleProblem",
                column: "GitHubTaskId",
                principalTable: "GitHubTask",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ModuleProblem_Modules_ModuleId",
                table: "ModuleProblem",
                column: "ModuleId",
                principalTable: "Modules",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_UserProblemCompletions_ModuleProblem_ModuleProblemId_ModuleId",
                table: "UserProblemCompletions",
                columns: new[] { "ModuleProblemId", "ModuleId" },
                principalTable: "ModuleProblem",
                principalColumns: new[] { "Id", "ModuleId" },
                onDelete: ReferentialAction.Restrict);
        }
    }
}
