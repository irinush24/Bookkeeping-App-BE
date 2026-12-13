using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookshopApp.Repository.Migrations
{
    /// <inheritdoc />
    public partial class AddLoanExtension : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ExtendedAt",
                table: "Loans",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                table: "Loans",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExtendedAt",
                table: "Loans");

            migrationBuilder.DropColumn(
                name: "xmin",
                table: "Loans");
        }
    }
}
