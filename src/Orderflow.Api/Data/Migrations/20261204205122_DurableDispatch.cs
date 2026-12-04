using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orderflow.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261204205122_DurableDispatch : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "dispatches",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                Payload = table.Column<string>(type: "jsonb", nullable: false),
                State = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                WarehouseReference = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                ShippedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                LastResult = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_dispatches", x => x.Id);
                table.ForeignKey(
                    name: "FK_dispatches_orders_OrderId",
                    column: x => x.OrderId,
                    principalTable: "orders",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "dispatch_attempts",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                DispatchId = table.Column<Guid>(type: "uuid", nullable: false),
                StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                FinishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                Result = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_dispatch_attempts", x => x.Id);
                table.ForeignKey(
                    name: "FK_dispatch_attempts_dispatches_DispatchId",
                    column: x => x.DispatchId,
                    principalTable: "dispatches",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "dispatch_jobs",
            columns: table => new
            {
                DispatchId = table.Column<Guid>(type: "uuid", nullable: false),
                Active = table.Column<bool>(type: "boolean", nullable: false),
                AvailableAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                LeaseUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                LeaseToken = table.Column<Guid>(type: "uuid", nullable: true),
                Failures = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_dispatch_jobs", x => x.DispatchId);
                table.ForeignKey(
                    name: "FK_dispatch_jobs_dispatches_DispatchId",
                    column: x => x.DispatchId,
                    principalTable: "dispatches",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_dispatch_attempts_DispatchId_StartedAt_Id",
            table: "dispatch_attempts",
            columns: new[] { "DispatchId", "StartedAt", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_dispatch_jobs_AvailableAt_DispatchId",
            table: "dispatch_jobs",
            columns: new[] { "AvailableAt", "DispatchId" },
            filter: " \"Active\" ");

        migrationBuilder.CreateIndex(
            name: "IX_dispatches_OrderId",
            table: "dispatches",
            column: "OrderId",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "dispatch_attempts");

        migrationBuilder.DropTable(
            name: "dispatch_jobs");

        migrationBuilder.DropTable(
            name: "dispatches");
    }
}
