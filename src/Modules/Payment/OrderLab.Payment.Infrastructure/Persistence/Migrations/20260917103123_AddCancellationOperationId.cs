using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrderLab.Payment.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCancellationOperationId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CancellationOperationId",
                schema: "payment",
                table: "payments",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CancellationOperationId",
                schema: "payment",
                table: "payments");
        }
    }
}
