using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BookshopApp.Repository.Migrations
{
    /// <inheritdoc />
    public partial class AddRequestQuantity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Quantity",
                table: "Requests",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Requests_Quantity_Positive",
                table: "Requests",
                sql: "\"Quantity\" >= 1");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Requests_Quantity_Positive",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "Quantity",
                table: "Requests");
        }
    }
}
