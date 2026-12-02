using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Travela.API.Migrations
{
    /// <inheritdoc />
    public partial class AddDriverDutyTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DriverActivities",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    StaffId = table.Column<int>(type: "int", nullable: false),
                    Start = table.Column<DateTime>(type: "datetime2", nullable: false),
                    End = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Source = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    TripId = table.Column<int>(type: "int", nullable: true),
                    BusId = table.Column<int>(type: "int", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Invalidated = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverActivities", x => x.Id);
                    table.CheckConstraint("CK_DriverActivities_Kind", "[Kind] IN ('Driving','OtherWork','Availability','Break','Rest') AND [Source]='Manual'");
                    table.CheckConstraint("CK_DriverActivities_Time", "[End] > [Start]");
                    table.ForeignKey(
                        name: "FK_DriverActivities_Buses_BusId",
                        column: x => x.BusId,
                        principalTable: "Buses",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_DriverActivities_CompanyStaff_StaffId_CompanyId",
                        columns: x => new { x.StaffId, x.CompanyId },
                        principalTable: "CompanyStaff",
                        principalColumns: new[] { "Id", "CompanyId" });
                    table.ForeignKey(
                        name: "FK_DriverActivities_Trips_TripId",
                        column: x => x.TripId,
                        principalTable: "Trips",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "DriverCoverages",
                columns: table => new
                {
                    StaffId = table.Column<int>(type: "int", nullable: false),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    Start = table.Column<DateTime>(type: "datetime2", nullable: false),
                    End = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DeclaredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DeclaredBy = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverCoverages", x => x.StaffId);
                    table.CheckConstraint("CK_DriverCoverages_Time", "[End] > [Start]");
                    table.ForeignKey(
                        name: "FK_DriverCoverages_CompanyStaff_StaffId_CompanyId",
                        columns: x => new { x.StaffId, x.CompanyId },
                        principalTable: "CompanyStaff",
                        principalColumns: new[] { "Id", "CompanyId" });
                });

            migrationBuilder.CreateTable(
                name: "DriverDutyAudits",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    StaffId = table.Column<int>(type: "int", nullable: true),
                    TripId = table.Column<int>(type: "int", nullable: true),
                    ActivityId = table.Column<long>(type: "bigint", nullable: true),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    At = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Action = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    BeforeJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    AfterJson = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverDutyAudits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DriverDutyAudits_Companies_CompanyId",
                        column: x => x.CompanyId,
                        principalTable: "Companies",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_DriverDutyAudits_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "DriverDutyEvaluations",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    TripId = table.Column<int>(type: "int", nullable: false),
                    At = table.Column<DateTime>(type: "datetime2", nullable: false),
                    RuleVersion = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    RulesJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    InputHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ResultJson = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DriverDutyEvaluations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DriverDutyEvaluations_Trips_TripId",
                        column: x => x.TripId,
                        principalTable: "Trips",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "TripDutyPlans",
                columns: table => new
                {
                    TripId = table.Column<int>(type: "int", nullable: false),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    Scope = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    UsesException = table.Column<bool>(type: "bit", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripDutyPlans", x => x.TripId);
                    table.ForeignKey(
                        name: "FK_TripDutyPlans_Trips_TripId",
                        column: x => x.TripId,
                        principalTable: "Trips",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "TripDutyStates",
                columns: table => new
                {
                    TripId = table.Column<int>(type: "int", nullable: false),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    EvaluationId = table.Column<long>(type: "bigint", nullable: true),
                    Status = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    VerifiedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    VerifiedBy = table.Column<int>(type: "int", nullable: true),
                    Warning = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripDutyStates", x => x.TripId);
                    table.ForeignKey(
                        name: "FK_TripDutyStates_DriverDutyEvaluations_EvaluationId",
                        column: x => x.EvaluationId,
                        principalTable: "DriverDutyEvaluations",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_TripDutyStates_Trips_TripId",
                        column: x => x.TripId,
                        principalTable: "Trips",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PlannedDriverActivities",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TripId = table.Column<int>(type: "int", nullable: false),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    StaffId = table.Column<int>(type: "int", nullable: false),
                    Start = table.Column<DateTime>(type: "datetime2", nullable: false),
                    End = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlannedDriverActivities", x => x.Id);
                    table.CheckConstraint("CK_PlannedDriverActivities_Value", "[End] > [Start] AND [Kind] IN ('Driving','OtherWork','Availability','Break','Rest')");
                    table.ForeignKey(
                        name: "FK_PlannedDriverActivities_CompanyStaff_StaffId_CompanyId",
                        columns: x => new { x.StaffId, x.CompanyId },
                        principalTable: "CompanyStaff",
                        principalColumns: new[] { "Id", "CompanyId" });
                    table.ForeignKey(
                        name: "FK_PlannedDriverActivities_TripDutyPlans_TripId",
                        column: x => x.TripId,
                        principalTable: "TripDutyPlans",
                        principalColumn: "TripId");
                });

            migrationBuilder.CreateTable(
                name: "TripVehicleMotions",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TripId = table.Column<int>(type: "int", nullable: false),
                    CompanyId = table.Column<int>(type: "int", nullable: false),
                    Start = table.Column<DateTime>(type: "datetime2", nullable: false),
                    End = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Moving = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripVehicleMotions", x => x.Id);
                    table.CheckConstraint("CK_TripVehicleMotions_Time", "[End] > [Start]");
                    table.ForeignKey(
                        name: "FK_TripVehicleMotions_TripDutyPlans_TripId",
                        column: x => x.TripId,
                        principalTable: "TripDutyPlans",
                        principalColumn: "TripId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_DriverActivities_BusId",
                table: "DriverActivities",
                column: "BusId");

            migrationBuilder.CreateIndex(
                name: "IX_DriverActivities_CompanyId_StaffId_Start_End",
                table: "DriverActivities",
                columns: new[] { "CompanyId", "StaffId", "Start", "End" });

            migrationBuilder.CreateIndex(
                name: "IX_DriverActivities_StaffId_CompanyId",
                table: "DriverActivities",
                columns: new[] { "StaffId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_DriverActivities_TripId",
                table: "DriverActivities",
                column: "TripId");

            migrationBuilder.CreateIndex(
                name: "IX_DriverCoverages_StaffId_CompanyId",
                table: "DriverCoverages",
                columns: new[] { "StaffId", "CompanyId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DriverDutyAudits_CompanyId_StaffId_At",
                table: "DriverDutyAudits",
                columns: new[] { "CompanyId", "StaffId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_DriverDutyAudits_TripId_At",
                table: "DriverDutyAudits",
                columns: new[] { "TripId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_DriverDutyAudits_UserId",
                table: "DriverDutyAudits",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_DriverDutyEvaluations_CompanyId_TripId_At",
                table: "DriverDutyEvaluations",
                columns: new[] { "CompanyId", "TripId", "At" });

            migrationBuilder.CreateIndex(
                name: "IX_DriverDutyEvaluations_TripId",
                table: "DriverDutyEvaluations",
                column: "TripId");

            migrationBuilder.CreateIndex(
                name: "IX_PlannedDriverActivities_CompanyId_StaffId_Start_End",
                table: "PlannedDriverActivities",
                columns: new[] { "CompanyId", "StaffId", "Start", "End" });

            migrationBuilder.CreateIndex(
                name: "IX_PlannedDriverActivities_StaffId_CompanyId",
                table: "PlannedDriverActivities",
                columns: new[] { "StaffId", "CompanyId" });

            migrationBuilder.CreateIndex(
                name: "IX_PlannedDriverActivities_TripId",
                table: "PlannedDriverActivities",
                column: "TripId");

            migrationBuilder.CreateIndex(
                name: "IX_TripDutyStates_CompanyId_Status",
                table: "TripDutyStates",
                columns: new[] { "CompanyId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_TripDutyStates_EvaluationId",
                table: "TripDutyStates",
                column: "EvaluationId");

            migrationBuilder.CreateIndex(
                name: "IX_TripVehicleMotions_TripId_Start",
                table: "TripVehicleMotions",
                columns: new[] { "TripId", "Start" });

            // Preserve every existing assignment. No invented activity or completeness declaration.
            migrationBuilder.Sql("""
                INSERT INTO TripDutyStates (TripId, CompanyId, Status, UpdatedAt)
                SELECT Id, CompanyId, N'Unable', SYSUTCDATETIME() FROM Trips;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DriverActivities");

            migrationBuilder.DropTable(
                name: "DriverCoverages");

            migrationBuilder.DropTable(
                name: "DriverDutyAudits");

            migrationBuilder.DropTable(
                name: "PlannedDriverActivities");

            migrationBuilder.DropTable(
                name: "TripDutyStates");

            migrationBuilder.DropTable(
                name: "TripVehicleMotions");

            migrationBuilder.DropTable(
                name: "DriverDutyEvaluations");

            migrationBuilder.DropTable(
                name: "TripDutyPlans");
        }
    }
}
