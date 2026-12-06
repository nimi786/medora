using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Medora.Api.Data.Migrations
{
    /// <summary>
    /// Decision D17 (Requirement 4, Option A): online consultation through EXTERNAL Zoom meeting links.
    /// <para>
    /// Additive only. No existing row is deleted and no existing column is changed:
    ///  • Appointments.ConsultationType (nvarchar(20), NOT NULL, default 'InPerson') — every existing appointment
    ///    becomes 'InPerson' through the column default;
    ///  • Appointments.MeetingLinkUpdatedAtUtc (nullable) — metadata only, null for every existing appointment;
    ///  • new table AppointmentMeetingLinks (one encrypted link per online appointment, deleted with its appointment);
    ///  • two CHECK constraints: allowed type values, and no physical check-in for online consultations.
    /// </para>
    /// <para>Down removes these again (any stored meeting links are deleted with the table).</para>
    /// </summary>
    public partial class AddOnlineConsultation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ConsultationType",
                table: "Appointments",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "InPerson");

            migrationBuilder.AddColumn<DateTime>(
                name: "MeetingLinkUpdatedAtUtc",
                table: "Appointments",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AppointmentMeetingLinks",
                columns: table => new
                {
                    AppointmentId = table.Column<int>(type: "int", nullable: false),
                    Url = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppointmentMeetingLinks", x => x.AppointmentId);
                    table.ForeignKey(
                        name: "FK_AppointmentMeetingLinks_Appointments_AppointmentId",
                        column: x => x.AppointmentId,
                        principalTable: "Appointments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Appointments_ConsultationType",
                table: "Appointments",
                sql: "[ConsultationType] IN ('InPerson','Online')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Appointments_OnlineNoCheckIn",
                table: "Appointments",
                sql: "[ConsultationType] = 'InPerson' OR ([Status] <> 'CheckedIn' AND [CheckedInAt] IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Appointments_OnlineNoCheckIn",
                table: "Appointments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Appointments_ConsultationType",
                table: "Appointments");

            migrationBuilder.DropTable(
                name: "AppointmentMeetingLinks");

            migrationBuilder.DropColumn(
                name: "MeetingLinkUpdatedAtUtc",
                table: "Appointments");

            migrationBuilder.DropColumn(
                name: "ConsultationType",
                table: "Appointments");
        }
    }
}
