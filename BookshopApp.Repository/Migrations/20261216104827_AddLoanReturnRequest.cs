using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookshopApp.Repository.Migrations
{
    /// <inheritdoc />
    public partial class AddLoanReturnRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "ReturnRequestedAt",
                table: "Loans",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReturnRequestedAt",
                table: "Loans");
        }
    }
}
