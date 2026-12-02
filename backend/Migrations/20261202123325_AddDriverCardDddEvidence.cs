using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Travela.API.Migrations
{
    /// <inheritdoc />
    public partial class AddDriverCardDddEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DriverActivities_Kind",
                table: "DriverActivities");

            migrationBuilder.AddColumn<bool>(
                name: "CardInserted",
                table: "DriverActivities",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "CrewMode",
                table: "DriverActivities",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "TachographUploadId",
                table: "DriverActivities",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DriverCardBindings",
                columns: table => new
                {
                    StaffId = table.Column<int>(type: "int", nullable: false),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    CardIdentity = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    HolderName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    LinkedBy = table.Column<int>(type: "int", nullable: false),
                    LinkedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverCardBindings", x => x.StaffId);
                    table.ForeignKey(
                        name: "FK_DriverCardBindings_CompanyStaff_StaffId_CompanyId",
                        columns: x => new { x.StaffId, x.CompanyId },
                        principalTable: "CompanyStaff",
                        principalColumns: new[] { "Id", "CompanyId" });
                    table.ForeignKey(
                        name: "FK_DriverCardBindings_Users_LinkedBy",
                        column: x => x.LinkedBy,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "TachographUploads",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    StaffId = table.Column<int>(type: "int", nullable: false),
                    UploadedBy = table.Column<int>(type: "int", nullable: false),
                    UploadedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Sha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CardIdentity = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: true),
                    HolderName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: true),
                    ParserVersion = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    SignatureStatus = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    Message = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    DownloadedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DataStart = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Cutoff = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Imported = table.Column<int>(type: "int", nullable: false),
                    Original = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    ParsedJson = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TachographUploads", x => x.Id);
                    table.UniqueConstraint("AK_TachographUploads_Id_CompanyId_StaffId", x => new { x.Id, x.CompanyId, x.StaffId });
                    table.ForeignKey(
                        name: "FK_TachographUploads_CompanyStaff_StaffId_CompanyId",
                        columns: x => new { x.StaffId, x.CompanyId },
                        principalTable: "CompanyStaff",
                        principalColumns: new[] { "Id", "CompanyId" });
                    table.ForeignKey(
                        name: "FK_TachographUploads_Users_UploadedBy",
                        column: x => x.UploadedBy,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_DriverActivities_TachographUploadId_CompanyId_StaffId",
                table: "DriverActivities",
                columns: new[] { "TachographUploadId", "CompanyId", "StaffId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_DriverActivities_Kind",
                table: "DriverActivities",
                sql: "([Source] IN ('Manual','FileImport') AND [Kind] IN ('Driving','OtherWork','Availability','Break','Rest') AND [TachographUploadId] IS NULL) OR ([Source]='DDD' AND [Kind] IN ('Driving','OtherWork','Availability','BreakRest','Unknown') AND [TachographUploadId] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_DriverCardBindings_CompanyId_CardIdentity",
                table: "DriverCardBindings",
                columns: new[] { "CompanyId", "CardIdentity" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DriverCardBindings_LinkedBy",
                table: "DriverCardBindings",
                column: "LinkedBy");

            migrationBuilder.CreateIndex(
                name: "IX_DriverCardBindings_StaffId_CompanyId",
                table: "DriverCardBindings",
                columns: new[] { "StaffId", "CompanyId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TachographUploads_CompanyId_StaffId_Sha256",
                table: "TachographUploads",
                columns: new[] { "CompanyId", "StaffId", "Sha256" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TachographUploads_StaffId_CompanyId",
                table: "TachographUploads",
                columns: new[] { "StaffId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_TachographUploads_UploadedBy",
                table: "TachographUploads",
                column: "UploadedBy");

            migrationBuilder.AddForeignKey(
                name: "FK_DriverActivities_TachographUploads_TachographUploadId_CompanyId_StaffId",
                table: "DriverActivities",
                columns: new[] { "TachographUploadId", "CompanyId", "StaffId" },
                principalTable: "TachographUploads",
                principalColumns: new[] { "Id", "CompanyId", "StaffId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM TachographUploads) OR EXISTS (SELECT 1 FROM DriverCardBindings) THROW 51000, 'DDD evidence exists. Use a forward migration; rollback must not delete evidence.', 1;");
            migrationBuilder.DropForeignKey(
                name: "FK_DriverActivities_TachographUploads_TachographUploadId_CompanyId_StaffId",
                table: "DriverActivities");

            migrationBuilder.DropTable(
                name: "DriverCardBindings");

            migrationBuilder.DropTable(
                name: "TachographUploads");

            migrationBuilder.DropIndex(
                name: "IX_DriverActivities_TachographUploadId_CompanyId_StaffId",
                table: "DriverActivities");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DriverActivities_Kind",
                table: "DriverActivities");

            migrationBuilder.DropColumn(
                name: "CardInserted",
                table: "DriverActivities");

            migrationBuilder.DropColumn(
                name: "CrewMode",
                table: "DriverActivities");

            migrationBuilder.DropColumn(
                name: "TachographUploadId",
                table: "DriverActivities");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DriverActivities_Kind",
                table: "DriverActivities",
                sql: "[Kind] IN ('Driving','OtherWork','Availability','Break','Rest') AND [Source] IN ('Manual','FileImport')");
        }
    }
}
