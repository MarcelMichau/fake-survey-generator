using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FakeSurveyGenerator.Surveys.Persistence.Migrations;

public partial class _20261209155308_AddSurveyDomain : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateSequence(
            name: "SurveyIds",
            schema: "surveys",
            incrementBy: 10);

        migrationBuilder.CreateSequence(
            name: "UserIds",
            schema: "surveys",
            incrementBy: 10);

        migrationBuilder.CreateTable(
            name: "Users",
            schema: "surveys",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false),
                DisplayName = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                EmailAddress = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                ExternalUserId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                CreatedOn = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Users", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Surveys",
            schema: "surveys",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false),
                OwnerId = table.Column<int>(type: "int", nullable: false),
                Topic = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                RespondentType = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                NumberOfRespondents = table.Column<int>(type: "int", nullable: false),
                CreatedOn = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Surveys", x => x.Id);
                table.ForeignKey(
                    name: "FK_Surveys_Users_OwnerId",
                    column: x => x.OwnerId,
                    principalSchema: "surveys",
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "SurveyOptions",
            schema: "surveys",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                OptionText = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                NumberOfVotes = table.Column<int>(type: "int", nullable: false),
                PreferredNumberOfVotes = table.Column<int>(type: "int", nullable: false),
                SurveyId = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SurveyOptions", x => x.Id);
                table.ForeignKey(
                    name: "FK_SurveyOptions_Surveys_SurveyId",
                    column: x => x.SurveyId,
                    principalSchema: "surveys",
                    principalTable: "Surveys",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_SurveyOptions_SurveyId",
            schema: "surveys",
            table: "SurveyOptions",
            column: "SurveyId");

        migrationBuilder.CreateIndex(
            name: "IX_Surveys_OwnerId_CreatedOn",
            schema: "surveys",
            table: "Surveys",
            columns: new[] { "OwnerId", "CreatedOn" });

        migrationBuilder.CreateIndex(
            name: "IX_Users_ExternalUserId",
            schema: "surveys",
            table: "Users",
            column: "ExternalUserId",
            unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "SurveyOptions",
            schema: "surveys");

        migrationBuilder.DropTable(
            name: "Surveys",
            schema: "surveys");

        migrationBuilder.DropTable(
            name: "Users",
            schema: "surveys");

        migrationBuilder.DropSequence(
            name: "SurveyIds",
            schema: "surveys");

        migrationBuilder.DropSequence(
            name: "UserIds",
            schema: "surveys");
    }
}
