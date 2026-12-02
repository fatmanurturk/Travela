using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Travela.API.Migrations
{
    /// <inheritdoc />
    public partial class AllowDriverActivityFileImport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DriverActivities_Kind",
                table: "DriverActivities");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DriverActivities_Kind",
                table: "DriverActivities",
                sql: "[Kind] IN ('Driving','OtherWork','Availability','Break','Rest') AND [Source] IN ('Manual','FileImport')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_DriverActivities_Kind",
                table: "DriverActivities");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DriverActivities_Kind",
                table: "DriverActivities",
                sql: "[Kind] IN ('Driving','OtherWork','Availability','Break','Rest') AND [Source]='Manual'");
        }
    }
}
