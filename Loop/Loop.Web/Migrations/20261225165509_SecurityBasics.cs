using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Loop.Web.Migrations
{
    /// <inheritdoc />
    public partial class SecurityBasics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Role",
                table: "Users",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "Parent");

            migrationBuilder.AddColumn<string>(
                name: "FileKey",
                table: "Shorts",
                type: "nvarchar(max)",
                nullable: true);

            // The old seed accounts share a published password. Remove them only if nobody changed it.
            migrationBuilder.Sql(
                "DELETE FROM Users WHERE Password = '$2a$11$p2ycaovI53KAt6CRNJmlVuCz8c8iEwhNUcaGrIspZ1gGNhPHBBiR2'");

            // The earliest remaining account becomes the Owner. If none remain, the setup page creates one.
            migrationBuilder.Sql(
                "UPDATE Users SET Role = 'Owner' WHERE Id = (SELECT MIN(Id) FROM Users)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Role",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "FileKey",
                table: "Shorts");

            migrationBuilder.InsertData(
                table: "Users",
                columns: new[] { "Id", "CreatedBy", "CreatedOn", "Email", "Name", "Password", "UpdatedBy", "UpdatedOn" },
                values: new object[,]
                {
                    { 1, "Seed", new DateTime(2025, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), "admin@Loop.com", "Default Admin", "$2a$11$p2ycaovI53KAt6CRNJmlVuCz8c8iEwhNUcaGrIspZ1gGNhPHBBiR2", null, null },
                    { 2, "Seed", new DateTime(2025, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), "sweety@loop.com", "Ashrita", "$2a$11$p2ycaovI53KAt6CRNJmlVuCz8c8iEwhNUcaGrIspZ1gGNhPHBBiR2", null, null }
                });
        }
    }
}
