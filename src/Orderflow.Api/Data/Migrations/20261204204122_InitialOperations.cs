using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace Orderflow.Api.Data.Migrations;

/// <inheritdoc />
public partial class _20261204204122_InitialOperations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "orders",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                ExternalOrderId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                State = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                AssessedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_orders", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "products",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Sku = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_products", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "order_events",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                Kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                Actor = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                Message = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_order_events", x => x.Id);
                table.ForeignKey(
                    name: "FK_order_events_orders_OrderId",
                    column: x => x.OrderId,
                    principalTable: "orders",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "order_lines",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OrderId = table.Column<Guid>(type: "uuid", nullable: false),
                ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                Quantity = table.Column<int>(type: "integer", nullable: false),
                AvailableAtAssessment = table.Column<int>(type: "integer", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_order_lines", x => x.Id);
                table.CheckConstraint("ck_line_quantity", " \"Quantity\" > 0 ");
                table.ForeignKey(
                    name: "FK_order_lines_orders_OrderId",
                    column: x => x.OrderId,
                    principalTable: "orders",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_order_lines_products_ProductId",
                    column: x => x.ProductId,
                    principalTable: "products",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "stock_balances",
            columns: table => new
            {
                ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                Physical = table.Column<int>(type: "integer", nullable: false),
                Reserved = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_stock_balances", x => x.ProductId);
                table.CheckConstraint("ck_stock_valid", " \"Reserved\" >= 0 AND \"Physical\" >= \"Reserved\" ");
                table.ForeignKey(
                    name: "FK_stock_balances_products_ProductId",
                    column: x => x.ProductId,
                    principalTable: "products",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "stock_receipts",
            columns: table => new
            {
                Reference = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                Quantity = table.Column<int>(type: "integer", nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_stock_receipts", x => x.Reference);
                table.CheckConstraint("ck_receipt_quantity", " \"Quantity\" > 0 ");
                table.ForeignKey(
                    name: "FK_stock_receipts_products_ProductId",
                    column: x => x.ProductId,
                    principalTable: "products",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "reservations",
            columns: table => new
            {
                OrderLineId = table.Column<Guid>(type: "uuid", nullable: false),
                Quantity = table.Column<int>(type: "integer", nullable: false),
                State = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_reservations", x => x.OrderLineId);
                table.CheckConstraint("ck_reservation_quantity", " \"Quantity\" > 0 ");
                table.ForeignKey(
                    name: "FK_reservations_order_lines_OrderLineId",
                    column: x => x.OrderLineId,
                    principalTable: "order_lines",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "stock_movements",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ProductId = table.Column<Guid>(type: "uuid", nullable: false),
                OrderId = table.Column<Guid>(type: "uuid", nullable: true),
                ReceiptReference = table.Column<string>(type: "character varying(64)", nullable: true),
                Kind = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                PhysicalDelta = table.Column<int>(type: "integer", nullable: false),
                ReservedDelta = table.Column<int>(type: "integer", nullable: false),
                Actor = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                At = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_stock_movements", x => x.Id);
                table.ForeignKey(
                    name: "FK_stock_movements_orders_OrderId",
                    column: x => x.OrderId,
                    principalTable: "orders",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_stock_movements_products_ProductId",
                    column: x => x.ProductId,
                    principalTable: "products",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_stock_movements_stock_receipts_ReceiptReference",
                    column: x => x.ReceiptReference,
                    principalTable: "stock_receipts",
                    principalColumn: "Reference",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.InsertData(
            table: "products",
            columns: new[] { "Id", "Name", "Sku" },
            values: new object[,]
            {
                { new Guid("00000000-0000-0000-0000-000000000011"), "Matkap ucu seti", "UCL-10" },
                { new Guid("00000000-0000-0000-0000-000000000012"), "Koruyucu gözlük", "GZL-20" },
                { new Guid("00000000-0000-0000-0000-000000000013"), "İş eldiveni", "ELV-30" }
            });

        migrationBuilder.InsertData(
            table: "stock_balances",
            columns: new[] { "ProductId", "Physical", "Reserved" },
            values: new object[,]
            {
                { new Guid("00000000-0000-0000-0000-000000000011"), 10, 0 },
                { new Guid("00000000-0000-0000-0000-000000000012"), 0, 0 },
                { new Guid("00000000-0000-0000-0000-000000000013"), 20, 0 }
            });

        migrationBuilder.InsertData(
            table: "stock_movements",
            columns: new[] { "Id", "Actor", "At", "Kind", "OrderId", "PhysicalDelta", "ProductId", "ReceiptReference", "ReservedDelta" },
            values: new object[,]
            {
                { new Guid("00000000-0000-0000-0001-000000000011"), "Başlangıç", new DateTimeOffset(new DateTime(2026, 12, 1, 8, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Opening", null, 10, new Guid("00000000-0000-0000-0000-000000000011"), null, 0 },
                { new Guid("00000000-0000-0000-0001-000000000013"), "Başlangıç", new DateTimeOffset(new DateTime(2026, 12, 1, 8, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Opening", null, 20, new Guid("00000000-0000-0000-0000-000000000013"), null, 0 }
            });

        migrationBuilder.CreateIndex(
            name: "IX_order_events_OrderId_Id",
            table: "order_events",
            columns: new[] { "OrderId", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_order_lines_OrderId_ProductId",
            table: "order_lines",
            columns: new[] { "OrderId", "ProductId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_order_lines_ProductId",
            table: "order_lines",
            column: "ProductId");

        migrationBuilder.CreateIndex(
            name: "IX_orders_Channel_ExternalOrderId",
            table: "orders",
            columns: new[] { "Channel", "ExternalOrderId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_orders_CreatedAt_Id",
            table: "orders",
            columns: new[] { "CreatedAt", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_orders_State_CreatedAt_Id",
            table: "orders",
            columns: new[] { "State", "CreatedAt", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_products_Sku",
            table: "products",
            column: "Sku",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_stock_movements_OrderId",
            table: "stock_movements",
            column: "OrderId");

        migrationBuilder.CreateIndex(
            name: "IX_stock_movements_ProductId_At_Id",
            table: "stock_movements",
            columns: new[] { "ProductId", "At", "Id" });

        migrationBuilder.CreateIndex(
            name: "IX_stock_movements_ReceiptReference",
            table: "stock_movements",
            column: "ReceiptReference");

        migrationBuilder.CreateIndex(
            name: "IX_stock_receipts_ProductId",
            table: "stock_receipts",
            column: "ProductId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "order_events");

        migrationBuilder.DropTable(
            name: "reservations");

        migrationBuilder.DropTable(
            name: "stock_balances");

        migrationBuilder.DropTable(
            name: "stock_movements");

        migrationBuilder.DropTable(
            name: "order_lines");

        migrationBuilder.DropTable(
            name: "stock_receipts");

        migrationBuilder.DropTable(
            name: "orders");

        migrationBuilder.DropTable(
            name: "products");
    }
}
