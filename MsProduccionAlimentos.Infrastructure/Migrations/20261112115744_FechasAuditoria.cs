using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MsProduccionAlimentos.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FechasAuditoria : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FechaCreacion",
                table: "Porciones",
                type: "datetimeoffset",
                nullable: false,
                defaultValueSql: "SWITCHOFFSET(SYSDATETIMEOFFSET(), '-04:00')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FechaModificacion",
                table: "Porciones",
                type: "datetimeoffset",
                nullable: false,
                defaultValueSql: "SWITCHOFFSET(SYSDATETIMEOFFSET(), '-04:00')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FechaCreacion",
                table: "Paquetes",
                type: "datetimeoffset",
                nullable: false,
                defaultValueSql: "SWITCHOFFSET(SYSDATETIMEOFFSET(), '-04:00')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FechaModificacion",
                table: "Paquetes",
                type: "datetimeoffset",
                nullable: false,
                defaultValueSql: "SWITCHOFFSET(SYSDATETIMEOFFSET(), '-04:00')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FechaCreacion",
                table: "OrdenItems",
                type: "datetimeoffset",
                nullable: false,
                defaultValueSql: "SWITCHOFFSET(SYSDATETIMEOFFSET(), '-04:00')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FechaModificacion",
                table: "OrdenItems",
                type: "datetimeoffset",
                nullable: false,
                defaultValueSql: "SWITCHOFFSET(SYSDATETIMEOFFSET(), '-04:00')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FechaCreacion",
                table: "OrdenesProd",
                type: "datetimeoffset",
                nullable: false,
                defaultValueSql: "SWITCHOFFSET(SYSDATETIMEOFFSET(), '-04:00')");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FechaModificacion",
                table: "OrdenesProd",
                type: "datetimeoffset",
                nullable: false,
                defaultValueSql: "SWITCHOFFSET(SYSDATETIMEOFFSET(), '-04:00')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FechaCreacion",
                table: "Porciones");

            migrationBuilder.DropColumn(
                name: "FechaModificacion",
                table: "Porciones");

            migrationBuilder.DropColumn(
                name: "FechaCreacion",
                table: "Paquetes");

            migrationBuilder.DropColumn(
                name: "FechaModificacion",
                table: "Paquetes");

            migrationBuilder.DropColumn(
                name: "FechaCreacion",
                table: "OrdenItems");

            migrationBuilder.DropColumn(
                name: "FechaModificacion",
                table: "OrdenItems");

            migrationBuilder.DropColumn(
                name: "FechaCreacion",
                table: "OrdenesProd");

            migrationBuilder.DropColumn(
                name: "FechaModificacion",
                table: "OrdenesProd");
        }
    }
}
