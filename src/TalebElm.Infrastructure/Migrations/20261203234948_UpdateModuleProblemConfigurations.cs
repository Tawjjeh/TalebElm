using System;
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
                name: "FK_ModuleProblem_GitHubTask_GitHubTaskId",
                table: "ModuleProblem");

            migrationBuilder.DropForeignKey(
                name: "FK_ModuleProblem_Modules_ModuleId",
                table: "ModuleProblem");

            migrationBuilder.DropForeignKey(
                name: "FK_UserProblemCompletions_ModuleProblem_ModuleProblemId_ModuleId",
                table: "UserProblemCompletions");

            migrationBuilder.DropForeignKey(
                name: "FK_UserProgresses_Modules_ModuleId",
                table: "UserProgresses");

            migrationBuilder.DropIndex(
                name: "IX_UserProgresses_ModuleId",
                table: "UserProgresses");

            migrationBuilder.DropIndex(
                name: "IX_LessonResources_LessonId",
                table: "LessonResources");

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

            migrationBuilder.AddColumn<Guid>(
                name: "TrackId",
                table: "UserProgresses",
                type: "TEXT",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AlterColumn<string>(
                name: "Handle",
                table: "UserExternalAccounts",
                type: "TEXT",
                maxLength: 64,
                nullable: false,
                collation: "NOCASE",
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldMaxLength: 64);

            migrationBuilder.AddColumn<Guid>(
                name: "ResourceId",
                table: "LessonResources",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_TrackEnrollments_UserId_TrackId",
                table: "TrackEnrollments",
                columns: new[] { "UserId", "TrackId" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_Modules_Id_TrackId",
                table: "Modules",
                columns: new[] { "Id", "TrackId" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_ModuleProblems_Id_ModuleId",
                table: "ModuleProblems",
                columns: new[] { "Id", "ModuleId" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_ModuleProblems",
                table: "ModuleProblems",
                column: "Id");

            migrationBuilder.CreateTable(
                name: "TaskVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    GitHubTaskId = table.Column<Guid>(type: "TEXT", nullable: false),
                    VersionTag = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    CommitSha = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    WorkflowFileSha = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    TestTreeSha = table.Column<string>(type: "TEXT", maxLength: 40, nullable: false),
                    Status = table.Column<int>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskVersions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TaskVersions_GitHubTask_GitHubTaskId",
                        column: x => x.GitHubTaskId,
                        principalTable: "GitHubTask",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_UserProgresses_ModuleId_TrackId",
                table: "UserProgresses",
                columns: new[] { "ModuleId", "TrackId" });

            migrationBuilder.CreateIndex(
                name: "IX_UserProgresses_UserId_TrackId",
                table: "UserProgresses",
                columns: new[] { "UserId", "TrackId" });

            migrationBuilder.CreateIndex(
                name: "IX_LessonResources_LessonId_Order",
                table: "LessonResources",
                columns: new[] { "LessonId", "Order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LessonResources_ResourceId",
                table: "LessonResources",
                column: "ResourceId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_GitHubTask_MinPassingTests_Positive",
                table: "GitHubTask",
                sql: "MinPassingTests IS NULL OR MinPassingTests > 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_GitHubTask_TemplateRepository_NotEmpty",
                table: "GitHubTask",
                sql: "length(trim(TemplateRepository)) > 0");

            migrationBuilder.CreateIndex(
                name: "IX_TaskVersions_GitHubTaskId",
                table: "TaskVersions",
                column: "GitHubTaskId",
                unique: true,
                filter: "Status = 1");

            migrationBuilder.CreateIndex(
                name: "IX_TaskVersions_GitHubTaskId_VersionTag",
                table: "TaskVersions",
                columns: new[] { "GitHubTaskId", "VersionTag" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_LessonResources_Resources_ResourceId",
                table: "LessonResources",
                column: "ResourceId",
                principalTable: "Resources",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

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

            migrationBuilder.AddForeignKey(
                name: "FK_UserProgresses_Modules_ModuleId_TrackId",
                table: "UserProgresses",
                columns: new[] { "ModuleId", "TrackId" },
                principalTable: "Modules",
                principalColumns: new[] { "Id", "TrackId" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_UserProgresses_TrackEnrollments_UserId_TrackId",
                table: "UserProgresses",
                columns: new[] { "UserId", "TrackId" },
                principalTable: "TrackEnrollments",
                principalColumns: new[] { "UserId", "TrackId" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LessonResources_Resources_ResourceId",
                table: "LessonResources");

            migrationBuilder.DropForeignKey(
                name: "FK_ModuleProblems_GitHubTask_GitHubTaskId",
                table: "ModuleProblems");

            migrationBuilder.DropForeignKey(
                name: "FK_ModuleProblems_Modules_ModuleId",
                table: "ModuleProblems");

            migrationBuilder.DropForeignKey(
                name: "FK_UserProblemCompletions_ModuleProblems_ModuleProblemId_ModuleId",
                table: "UserProblemCompletions");

            migrationBuilder.DropForeignKey(
                name: "FK_UserProgresses_Modules_ModuleId_TrackId",
                table: "UserProgresses");

            migrationBuilder.DropForeignKey(
                name: "FK_UserProgresses_TrackEnrollments_UserId_TrackId",
                table: "UserProgresses");

            migrationBuilder.DropTable(
                name: "TaskVersions");

            migrationBuilder.DropIndex(
                name: "IX_UserProgresses_ModuleId_TrackId",
                table: "UserProgresses");

            migrationBuilder.DropIndex(
                name: "IX_UserProgresses_UserId_TrackId",
                table: "UserProgresses");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_TrackEnrollments_UserId_TrackId",
                table: "TrackEnrollments");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_Modules_Id_TrackId",
                table: "Modules");

            migrationBuilder.DropIndex(
                name: "IX_LessonResources_LessonId_Order",
                table: "LessonResources");

            migrationBuilder.DropIndex(
                name: "IX_LessonResources_ResourceId",
                table: "LessonResources");

            migrationBuilder.DropCheckConstraint(
                name: "CK_GitHubTask_MinPassingTests_Positive",
                table: "GitHubTask");

            migrationBuilder.DropCheckConstraint(
                name: "CK_GitHubTask_TemplateRepository_NotEmpty",
                table: "GitHubTask");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_ModuleProblems_Id_ModuleId",
                table: "ModuleProblems");

            migrationBuilder.DropPrimaryKey(
                name: "PK_ModuleProblems",
                table: "ModuleProblems");

            migrationBuilder.DropColumn(
                name: "TrackId",
                table: "UserProgresses");

            migrationBuilder.DropColumn(
                name: "ResourceId",
                table: "LessonResources");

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

            migrationBuilder.AlterColumn<string>(
                name: "Handle",
                table: "UserExternalAccounts",
                type: "TEXT",
                maxLength: 64,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldMaxLength: 64,
                oldCollation: "NOCASE");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_ModuleProblem_Id_ModuleId",
                table: "ModuleProblem",
                columns: new[] { "Id", "ModuleId" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_ModuleProblem",
                table: "ModuleProblem",
                column: "Id");

            migrationBuilder.CreateIndex(
                name: "IX_UserProgresses_ModuleId",
                table: "UserProgresses",
                column: "ModuleId");

            migrationBuilder.CreateIndex(
                name: "IX_LessonResources_LessonId",
                table: "LessonResources",
                column: "LessonId");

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

            migrationBuilder.AddForeignKey(
                name: "FK_UserProgresses_Modules_ModuleId",
                table: "UserProgresses",
                column: "ModuleId",
                principalTable: "Modules",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
