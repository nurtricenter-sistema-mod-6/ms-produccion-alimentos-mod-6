using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MsProduccionAlimentos.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CorteD1YReplicaPlanes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Etiqueta_NumeroId",
                table: "Paquetes",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(50)",
                oldMaxLength: 50);

            migrationBuilder.AlterColumn<string>(
                name: "Etiqueta_NombrePaciente",
                table: "Paquetes",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(200)",
                oldMaxLength: 200);

            migrationBuilder.AlterColumn<string>(
                name: "Etiqueta_DireccionEntrega",
                table: "Paquetes",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(300)",
                oldMaxLength: 300);

            migrationBuilder.AlterColumn<Guid>(
                name: "EncargadoCocinaId",
                table: "OrdenesProd",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AddColumn<string>(
                name: "Origen",
                table: "OrdenesProd",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "MANUAL");

            migrationBuilder.CreateTable(
                name: "PlanesReplica",
                columns: table => new
                {
                    PlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PacienteId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanesReplica", x => x.PlanId);
                });

            migrationBuilder.CreateTable(
                name: "DiasPlanReplica",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NumeroDia = table.Column<int>(type: "int", nullable: false),
                    Fecha = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiasPlanReplica", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DiasPlanReplica_PlanesReplica_PlanId",
                        column: x => x.PlanId,
                        principalTable: "PlanesReplica",
                        principalColumn: "PlanId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RecetasDiaPlanReplica",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DiaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TipoComida = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    RecetaId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Nombre = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Cantidad = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    Unidad = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecetasDiaPlanReplica", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RecetasDiaPlanReplica_DiasPlanReplica_DiaId",
                        column: x => x.DiaId,
                        principalTable: "DiasPlanReplica",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "UX_OrdenesProd_Fecha_Corte",
                table: "OrdenesProd",
                column: "Fecha",
                unique: true,
                filter: "[Origen] = 'CORTE'");

            migrationBuilder.CreateIndex(
                name: "IX_DiasPlanReplica_PlanId_Fecha",
                table: "DiasPlanReplica",
                columns: new[] { "PlanId", "Fecha" });

            migrationBuilder.CreateIndex(
                name: "IX_PlanesReplica_PacienteId",
                table: "PlanesReplica",
                column: "PacienteId");

            migrationBuilder.CreateIndex(
                name: "IX_RecetasDiaPlanReplica_DiaId",
                table: "RecetasDiaPlanReplica",
                column: "DiaId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RecetasDiaPlanReplica");

            migrationBuilder.DropTable(
                name: "DiasPlanReplica");

            migrationBuilder.DropTable(
                name: "PlanesReplica");

            migrationBuilder.DropIndex(
                name: "UX_OrdenesProd_Fecha_Corte",
                table: "OrdenesProd");

            migrationBuilder.DropColumn(
                name: "Origen",
                table: "OrdenesProd");

            migrationBuilder.AlterColumn<string>(
                name: "Etiqueta_NumeroId",
                table: "Paquetes",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(50)",
                oldMaxLength: 50,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Etiqueta_NombrePaciente",
                table: "Paquetes",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(200)",
                oldMaxLength: 200,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Etiqueta_DireccionEntrega",
                table: "Paquetes",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(300)",
                oldMaxLength: 300,
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "EncargadoCocinaId",
                table: "OrdenesProd",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);
        }
    }
}
