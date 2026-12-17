using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NutriApi.Migrations
{
    /// <inheritdoc />
    public partial class AgregarBienestarDiario : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CalidadSueno",
                table: "RegistrosDiariosPacientes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Energia",
                table: "RegistrosDiariosPacientes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Estres",
                table: "RegistrosDiariosPacientes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "HorasSueno",
                table: "RegistrosDiariosPacientes",
                type: "numeric",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ObservacionesBienestar",
                table: "RegistrosDiariosPacientes",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RecuperacionFisica",
                table: "RegistrosDiariosPacientes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RendimientoDeportivo",
                table: "RegistrosDiariosPacientes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_RegistrosDiariosPacientes_CalidadSueno",
                table: "RegistrosDiariosPacientes",
                sql: "\"CalidadSueno\" BETWEEN 1 AND 5");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RegistrosDiariosPacientes_Energia",
                table: "RegistrosDiariosPacientes",
                sql: "\"Energia\" BETWEEN 1 AND 5");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RegistrosDiariosPacientes_Estres",
                table: "RegistrosDiariosPacientes",
                sql: "\"Estres\" BETWEEN 1 AND 5");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RegistrosDiariosPacientes_HorasSueno",
                table: "RegistrosDiariosPacientes",
                sql: "\"HorasSueno\" BETWEEN 0 AND 24");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RegistrosDiariosPacientes_RecuperacionFisica",
                table: "RegistrosDiariosPacientes",
                sql: "\"RecuperacionFisica\" BETWEEN 1 AND 5");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RegistrosDiariosPacientes_RendimientoDeportivo",
                table: "RegistrosDiariosPacientes",
                sql: "\"RendimientoDeportivo\" BETWEEN 1 AND 5");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_RegistrosDiariosPacientes_CalidadSueno",
                table: "RegistrosDiariosPacientes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RegistrosDiariosPacientes_Energia",
                table: "RegistrosDiariosPacientes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RegistrosDiariosPacientes_Estres",
                table: "RegistrosDiariosPacientes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RegistrosDiariosPacientes_HorasSueno",
                table: "RegistrosDiariosPacientes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RegistrosDiariosPacientes_RecuperacionFisica",
                table: "RegistrosDiariosPacientes");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RegistrosDiariosPacientes_RendimientoDeportivo",
                table: "RegistrosDiariosPacientes");

            migrationBuilder.DropColumn(
                name: "CalidadSueno",
                table: "RegistrosDiariosPacientes");

            migrationBuilder.DropColumn(
                name: "Energia",
                table: "RegistrosDiariosPacientes");

            migrationBuilder.DropColumn(
                name: "Estres",
                table: "RegistrosDiariosPacientes");

            migrationBuilder.DropColumn(
                name: "HorasSueno",
                table: "RegistrosDiariosPacientes");

            migrationBuilder.DropColumn(
                name: "ObservacionesBienestar",
                table: "RegistrosDiariosPacientes");

            migrationBuilder.DropColumn(
                name: "RecuperacionFisica",
                table: "RegistrosDiariosPacientes");

            migrationBuilder.DropColumn(
                name: "RendimientoDeportivo",
                table: "RegistrosDiariosPacientes");
        }
    }
}
