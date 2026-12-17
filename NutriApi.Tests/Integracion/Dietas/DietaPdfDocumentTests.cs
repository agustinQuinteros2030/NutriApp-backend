using System.Text;
using System.Text.RegularExpressions;
using NutriApi.DTOs.Pdf;
using NutriApi.DTOs.PlanPaciente;
using NutriApi.Services.Pdf;
using QuestPDF.Infrastructure;

namespace NutriApi.Tests.Integracion.Dietas;

public class DietaPdfDocumentTests
{
    [Fact]
    public void PlanBreveConDosMenusComplementosEIndicacionesOcupaUnaPagina()
    {
        var plan = CrearPlan([
            new()
            {
                Nombre = "Menú principal",
                EsPredeterminada = true,
                Items = [CrearAlimento(1)]
            },
            new()
            {
                Nombre = "Menú alternativo",
                Items = [CrearAlimento(2)]
            }
        ]);

        Assert.Equal(1, ContarPaginas(GenerarPdf(plan)));
    }

    [Fact]
    public void UnMenuMasAltoQueUnaPaginaSePuedeRenderizarCompleto()
    {
        var plan = CrearPlan([
            new()
            {
                Nombre = "Menú principal",
                EsPredeterminada = true,
                Items = Enumerable.Range(1, 54).Select(CrearAlimento).ToList()
            }
        ]);

        Assert.InRange(ContarPaginas(GenerarPdf(plan)), 2, 4);
    }

    private static MiPlanDto CrearPlan(List<MiPlanOpcionDto> menus) => new()
    {
        Nombre = "Plan QA THRESH",
        FechaInicio = new DateOnly(2026, 12, 16),
        Version = 2,
        ObservacionesGenerales = "Indicaciones generales para el plan QA.",
        Hidratacion = new() { MililitrosDiarios = 2500, Observaciones = "Distribuir durante el día." },
        Suplementacion = new()
        {
            ObservacionesGenerales = "Suplementación QA",
            Items = [new() { Nombre = "Suplemento QA", Cantidad = 2.5m, Unidad = "g", Indicaciones = "Con agua." }]
        },
        Comidas = [
            new()
            {
                Nombre = "Desayuno",
                Tipo = "Desayuno",
                Secciones = [new() { Nombre = "General", Opciones = menus }]
            }
        ]
    };

    private static MiPlanItemDto CrearAlimento(int orden) => new()
    {
        Alimento = $"Alimento QA {orden}",
        Orden = orden,
        Cantidad = 150.25m,
        UnidadMedida = "Gramos",
        Indicaciones = "Pesar antes de servir."
    };

    private static byte[] GenerarPdf(MiPlanDto plan)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        return new DietaPdfDocument(new()
        {
            Plan = plan,
            NombrePaciente = "Paciente QA",
            NombreNutricionista = "Nutricionista QA"
        }).Generar();
    }

    private static int ContarPaginas(byte[] pdf)
    {
        Assert.True(pdf.AsSpan().StartsWith("%PDF-"u8));
        // QuestPDF escribe las entradas del árbol de páginas fuera de los streams comprimidos.
        return Regex.Matches(Encoding.Latin1.GetString(pdf), @"/Type\s+/Page\b").Count;
    }
}
