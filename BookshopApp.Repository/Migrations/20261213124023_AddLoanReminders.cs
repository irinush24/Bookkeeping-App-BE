using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookshopApp.Repository.Migrations
{
    /// <inheritdoc />
    public partial class AddLoanReminders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DueReminderSentAt",
                table: "Loans",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "OverdueNoticeSentAt",
                table: "Loans",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DueReminderSentAt",
                table: "Loans");

            migrationBuilder.DropColumn(
                name: "OverdueNoticeSentAt",
                table: "Loans");
        }
    }
}
