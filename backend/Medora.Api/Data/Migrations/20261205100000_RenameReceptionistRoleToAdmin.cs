using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Medora.Api.Data.Migrations
{
    /// <summary>
    /// Decision D15: renames the existing Receptionist role to Admin IN PLACE.
    /// <para>
    /// Only the name columns of ONE row in AspNetRoles change (fixed role ID 7a1f0d3e-0000-4000-8000-000000000003).
    /// The role ID, its concurrency stamp and every AspNetUserRoles link stay exactly as they are, so all existing
    /// Receptionist users become Admin users automatically, with their accounts, passwords, appointments and other
    /// records untouched. No table, column, index or row is created, dropped or deleted.
    /// </para>
    /// <para>
    /// Safety checks run first, inside the migration's transaction. If the expected row is missing, or another role
    /// called "Admin" already exists, the migration stops with an error and nothing is changed.
    /// </para>
    /// </summary>
    public partial class RenameReceptionistRoleToAdmin : Migration
    {
        private const string RoleId = "7a1f0d3e-0000-4000-8000-000000000003";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"""
                IF NOT EXISTS (SELECT 1 FROM [AspNetRoles] WHERE [Id] = '{RoleId}' AND [NormalizedName] IN (N'RECEPTIONIST', N'ADMIN'))
                    THROW 50001, N'Medora migration stopped: the Receptionist role row ({RoleId}) was not found. Nothing was changed.', 1;
                IF EXISTS (SELECT 1 FROM [AspNetRoles] WHERE [NormalizedName] = N'ADMIN' AND [Id] <> '{RoleId}')
                    THROW 50002, N'Medora migration stopped: a different role named Admin already exists. Nothing was changed.', 1;
                """);

            migrationBuilder.UpdateData(
                table: "AspNetRoles",
                keyColumn: "Id",
                keyValue: new Guid(RoleId),
                columns: new[] { "Name", "NormalizedName" },
                values: new object[] { "Admin", "ADMIN" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Reverses the rename only (the same single row); user-role links are unaffected either way.
            migrationBuilder.Sql($"""
                IF EXISTS (SELECT 1 FROM [AspNetRoles] WHERE [NormalizedName] = N'RECEPTIONIST' AND [Id] <> '{RoleId}')
                    THROW 50003, N'Medora migration rollback stopped: a different role named Receptionist already exists. Nothing was changed.', 1;
                """);

            migrationBuilder.UpdateData(
                table: "AspNetRoles",
                keyColumn: "Id",
                keyValue: new Guid(RoleId),
                columns: new[] { "Name", "NormalizedName" },
                values: new object[] { "Receptionist", "RECEPTIONIST" });
        }
    }
}
