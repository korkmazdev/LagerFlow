using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LagerFlow.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderStatusHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "OrderStatusChanges",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    AtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ChangedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderStatusChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OrderStatusChanges_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OrderStatusChanges_OrderId",
                table: "OrderStatusChanges",
                column: "OrderId");

            // Orders that existed before this table: we know when they were placed, but not when
            // they moved on. Write the placement, and the current status marked "legacy" so the UI
            // can say the time is unknown instead of showing a made-up one.
            migrationBuilder.Sql("""
                INSERT INTO OrderStatusChanges (OrderId, Status, AtUtc, ChangedBy)
                SELECT Id, 'Pending', CreatedAtUtc, 'system' FROM Orders;

                INSERT INTO OrderStatusChanges (OrderId, Status, AtUtc, ChangedBy)
                SELECT Id, Status, CreatedAtUtc, 'legacy' FROM Orders WHERE Status <> 'Pending';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OrderStatusChanges");
        }
    }
}
