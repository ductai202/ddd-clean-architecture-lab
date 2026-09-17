using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrderLab.Ordering.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReservationsReleased : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ReservationsReleased",
                schema: "ordering",
                table: "orders",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReservationsReleased",
                schema: "ordering",
                table: "orders");
        }
    }
}
