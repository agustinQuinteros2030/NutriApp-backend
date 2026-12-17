using System.Globalization;
using NutriApi.DTOs.Pdf;
using NutriApi.DTOs.PlanPaciente;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace NutriApi.Services.Pdf;

public class DietaPdfDocument
{
    private readonly DietaPdfDatos _datos;

    private const string FondoPagina = "#101113";
    private const string Tarjeta = "#191A1E";
    private const string Fondo = "#222329";
    private const string FondoDestacado = "#302027";
    private const string Acento = "#FF7079";
    private const string Texto = "#F4F4F5";
    private const string TextoSecundario = "#BFC1C9";
    private const string Borde = "#3D3F48";

    public DietaPdfDocument(DietaPdfDatos datos)
    {
        _datos = datos;
    }

    public byte[] Generar()
    {
        var documento = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);

                page.MarginHorizontal(30);
                page.MarginVertical(26);

                page.PageColor(FondoPagina);

                page.DefaultTextStyle(estilo => estilo.FontSize(10).FontColor(Texto));

                page.Header().Element(ConstruirEncabezado);

                page.Content()
                    .PaddingVertical(12)
                    .Column(columna =>
                    {
                        columna.Spacing(10);

                        columna.Item().Element(ConstruirResumen);

                        if (_datos.Plan.Hidratacion is not null)
                        {
                            columna.Item().Element(ConstruirHidratacion);
                        }

                        if (_datos.Plan.Suplementacion is not null)
                        {
                            columna.Item().Element(ConstruirSuplementacion);
                        }

                        if (!string.IsNullOrWhiteSpace(_datos.Plan.ObservacionesGenerales))
                        {
                            columna.Item().Element(ConstruirObservaciones);
                        }

                        foreach (var comida in _datos.Plan.Comidas)
                        {
                            columna.Item().Element(contenedor => ConstruirComida(contenedor, comida));
                        }
                    });

                page.Footer()
                    .BorderTop(1)
                    .BorderColor(Borde)
                    .PaddingTop(8)
                    .Row(fila =>
                    {
                        fila.RelativeItem()
                            .Text($"Plan nutricional · {_datos.NombrePaciente}")
                            .FontSize(8)
                            .FontColor(TextoSecundario);

                        fila.AutoItem()
                            .Text(texto =>
                            {
                                texto.DefaultTextStyle(estilo =>
                                    estilo.FontSize(8).FontColor(TextoSecundario)
                                );

                                texto.Span("Página ");

                                texto.CurrentPageNumber();

                                texto.Span(" de ");

                                texto.TotalPages();
                            });
                    });
            });
        });

        return documento.GeneratePdf();
    }

    // ==========================================
    // ENCABEZADO
    // ==========================================

    private void ConstruirEncabezado(IContainer container)
    {
        container
            .Background(Tarjeta)
            .BorderBottom(2)
            .BorderColor(Acento)
            .PaddingHorizontal(14)
            .PaddingVertical(9)
            .Row(fila =>
            {
                fila.RelativeItem()
                    .PaddingRight(12)
                    .Column(columna =>
                    {
                        columna.Spacing(3);
                        columna.Item().Text(texto =>
                        {
                            texto.DefaultTextStyle(estilo => estilo.FontSize(9));
                            texto.Span("THRESH").Bold().FontColor(Acento);
                            texto.Span(" · PLAN NUTRICIONAL").SemiBold().FontColor(TextoSecundario);
                        });
                        columna.Item().Text(_datos.NombrePaciente).FontSize(17).Bold();
                    });

                fila.AutoItem()
                    .AlignBottom()
                    .Text($"VERSIÓN {_datos.Plan.Version}")
                    .FontSize(9)
                    .SemiBold()
                    .FontColor(Acento);
            });
    }

    // ==========================================
    // RESUMEN
    // ==========================================

    private void ConstruirResumen(IContainer container)
    {
        container
            .Border(1)
            .BorderColor(Borde)
            .Background(Fondo)
            .Padding(12)
            .Column(columna =>
            {
                columna.Spacing(5);

                columna.Item().Text(_datos.Plan.Nombre).FontSize(16).Bold();

                if (!string.IsNullOrWhiteSpace(_datos.Plan.Descripcion))
                {
                    columna.Item().Text(_datos.Plan.Descripcion).FontColor(TextoSecundario);
                }

                columna.Item().Text($"Nutricionista: {_datos.NombreNutricionista}").SemiBold();

                columna
                    .Item()
                    .Text(
                        $"Desde {FormatearFecha(_datos.Plan.FechaInicio)}"
                            + (
                                _datos.Plan.FechaFin.HasValue
                                    ? $" hasta {FormatearFecha(_datos.Plan.FechaFin.Value)}"
                                    : string.Empty
                            )
                    );

                columna.Item().PaddingTop(5).Element(ConstruirTotales);
                var objetivos = FormatearObjetivos(_datos.Plan.Objetivos);
                if (objetivos is not null)
                {
                    columna.Item().Text($"Objetivos diarios · {objetivos}").FontSize(9).FontColor(TextoSecundario);
                }
            });
    }

    private void ConstruirTotales(IContainer container)
    {
        var totales = _datos.Plan.Totales;

        container
            .Background(FondoDestacado)
            .Padding(8)
            .Row(fila =>
            {
                CrearMetrica(fila, FormatearNumero(totales.Calorias), "kcal");

                CrearMetrica(fila, FormatearNumero(totales.Proteinas), "Proteínas");

                CrearMetrica(fila, FormatearNumero(totales.Carbohidratos), "Carbohidratos");

                CrearMetrica(fila, FormatearNumero(totales.Grasas), "Grasas");
            });
    }

    private static void CrearMetrica(RowDescriptor fila, string valor, string label)
    {
        fila.RelativeItem()
            .AlignCenter()
            .Column(columna =>
            {
                columna.Item().AlignCenter().Text(valor).Bold().FontSize(14).FontColor(Acento);

                columna.Item().AlignCenter().Text(label).FontSize(8).FontColor(TextoSecundario);
            });
    }

    // ==========================================
    // COMIDA
    // ==========================================

    private void ConstruirComida(IContainer container, MiPlanComidaDto comida)
    {
        container
            .EnsureSpace(86)
            .Border(1)
            .BorderColor(Borde)
            .Background(Tarjeta)
            .Column(columna =>
            {
                columna
                    .Item()
                    .Background(Fondo)
                    .BorderLeft(2)
                    .BorderColor(Acento)
                    .Padding(8)
                    .Row(fila =>
                    {
                        fila.RelativeItem().PaddingRight(8)
                            .Text(comida.Nombre)
                            .FontSize(15)
                            .Bold()
                            .FontColor(Colors.White);

                        fila.AutoItem().Text(comida.Tipo).FontSize(9).FontColor(TextoSecundario);
                    });

                columna
                    .Item()
                    .Padding(10)
                    .Column(contenido =>
                    {
                        contenido.Spacing(8);

                        if (!string.IsNullOrWhiteSpace(comida.Observaciones))
                        {
                            contenido.Item().Text(comida.Observaciones).FontColor(TextoSecundario);
                        }

                        var objetivos = FormatearObjetivos(comida.Objetivos);
                        if (objetivos is not null)
                        {
                            contenido.Item().Text($"Objetivos · {objetivos}").FontSize(9).FontColor(TextoSecundario);
                        }

                        foreach (var seccion in comida.Secciones)
                        {
                            contenido.Item().Element(c => ConstruirSeccion(c, seccion));
                        }
                    });
            });
    }

    private void ConstruirSeccion(IContainer container, MiPlanSeccionDto seccion)
    {
        container.EnsureSpace(58).Column(columna =>
        {
            columna.Spacing(7);

            columna.Item().Text(seccion.Nombre).SemiBold().FontSize(11).FontColor(Acento);

            if (!string.IsNullOrWhiteSpace(seccion.Observaciones))
            {
                columna.Item().Text(seccion.Observaciones).FontSize(9).FontColor(TextoSecundario);
            }

            foreach (var opcion in seccion.Opciones)
            {
                columna.Item().Element(c => ConstruirOpcion(c, opcion));
            }
        });
    }

    private void ConstruirOpcion(IContainer container, MiPlanOpcionDto opcion)
    {
        container
            .EnsureSpace(60)
            .Border(1)
            .BorderColor(opcion.EsPredeterminada ? Acento : Borde)
            .Background(opcion.EsPredeterminada ? FondoDestacado : Fondo)
            .Padding(8)
            .Decoration(decoracion =>
            {
                decoracion.Before().Row(fila =>
                {
                    fila.RelativeItem().PaddingRight(8).Text(opcion.Nombre).SemiBold();

                    if (opcion.EsPredeterminada)
                    {
                        fila.AutoItem()
                            .Text("MENÚ PRINCIPAL")
                            .FontSize(8)
                            .SemiBold()
                            .FontColor(Acento);
                    }
                });

                decoracion.Content().Column(columna =>
                {
                    if (!string.IsNullOrWhiteSpace(opcion.Observaciones))
                    {
                        columna.Item().PaddingTop(5)
                            .Text(opcion.Observaciones).FontSize(9).FontColor(TextoSecundario);
                    }

                    foreach (var item in opcion.Items)
                    {
                        columna.Item().PaddingTop(4).Element(c => ConstruirItem(c, item));
                    }
                });
            });
    }

    private void ConstruirItem(IContainer container, MiPlanItemDto item)
    {
        container
            .EnsureSpace(25)
            .PaddingVertical(2)
            .Column(columna =>
            {
                columna
                    .Item()
                    .Row(fila =>
                    {
                        fila.RelativeItem().PaddingRight(8).Text(item.Alimento).SemiBold();

                        fila.AutoItem()
                            .Text(
                                $"{FormatearNumero(item.Cantidad)} {FormatearUnidad(item.UnidadMedida)}"
                            )
                            .SemiBold()
                            .FontColor(Acento);
                    });

                if (!string.IsNullOrWhiteSpace(item.Indicaciones))
                {
                    columna.Item().Text(item.Indicaciones).FontSize(8).FontColor(TextoSecundario);
                }

                if (item.Alternativas.Count > 0)
                {
                    columna
                        .Item()
                        .PaddingTop(3)
                        .Text("Equivalencias")
                        .FontSize(8)
                        .SemiBold()
                        .FontColor(Acento);

                    foreach (var alternativa in item.Alternativas)
                    {
                        columna
                            .Item()
                            .PaddingLeft(10)
                            .Text(
                                $"• {alternativa.Alimento}: "
                                    + $"{FormatearNumero(alternativa.CantidadCalculada)} "
                                    + $"{FormatearUnidad(alternativa.UnidadMedida)}"
                            )
                            .FontSize(8)
                            .FontColor(TextoSecundario);
                    }
                }
            });
    }

    // ==========================================
    // HIDRATACIÓN
    // ==========================================

    private void ConstruirHidratacion(IContainer container)
    {
        var hidratacion = _datos.Plan.Hidratacion!;

        container
            .EnsureSpace(44)
            .Background(Fondo)
            .Border(1)
            .BorderColor(Borde)
            .Padding(9)
            .Column(columna =>
            {
                columna.Item().Text("HIDRATACIÓN").Bold().FontSize(11).FontColor(Acento);

                var pauta = new List<string>();
                if (hidratacion.MililitrosDiarios.HasValue)
                    pauta.Add($"{hidratacion.MililitrosDiarios.Value} ml diarios");
                if (hidratacion.VasosDiarios.HasValue)
                    pauta.Add($"{hidratacion.VasosDiarios.Value} vasos");
                if (pauta.Count > 0)
                    columna.Item().PaddingTop(4).Text(string.Join(" · ", pauta));

                if (!string.IsNullOrWhiteSpace(hidratacion.Observaciones))
                {
                    columna
                        .Item()
                        .PaddingTop(3)
                        .Text(hidratacion.Observaciones)
                        .FontColor(TextoSecundario);
                }
            });
    }

    // ==========================================
    // SUPLEMENTACIÓN
    // ==========================================

    private void ConstruirSuplementacion(IContainer container)
    {
        var suplementacion = _datos.Plan.Suplementacion!;

        container
            .EnsureSpace(48)
            .Background(Fondo)
            .Border(1)
            .BorderColor(Borde)
            .Padding(9)
            .Column(columna =>
            {
                columna.Spacing(4);

                columna.Item().Text("SUPLEMENTACIÓN").Bold().FontSize(11).FontColor(Acento);

                if (!string.IsNullOrWhiteSpace(suplementacion.ObservacionesGenerales))
                {
                    columna
                        .Item()
                        .Text(suplementacion.ObservacionesGenerales)
                        .FontColor(TextoSecundario);
                }

                foreach (var item in suplementacion.Items)
                {
                    var cantidad = item.Cantidad.HasValue
                        ? $"{FormatearNumero(item.Cantidad.Value)} {item.Unidad}"
                        : "Cantidad no indicada";

                    columna
                        .Item()
                        .Text(
                            $"• {item.Nombre} — {cantidad}"
                                + (
                                    !string.IsNullOrWhiteSpace(item.Momento)
                                        ? $" · {item.Momento}"
                                        : string.Empty
                                )
                        );

                    if (!string.IsNullOrWhiteSpace(item.Indicaciones))
                    {
                        columna
                            .Item()
                            .PaddingLeft(10)
                            .Text(item.Indicaciones)
                            .FontSize(9)
                            .FontColor(TextoSecundario);
                    }
                }
            });
    }

    // ==========================================
    // OBSERVACIONES GENERALES
    // ==========================================

    private void ConstruirObservaciones(IContainer container)
    {
        container
            .EnsureSpace(40)
            .Background(Tarjeta)
            .BorderLeft(2)
            .BorderColor(Borde)
            .Padding(9)
            .Column(columna =>
            {
                columna.Item().Text("INDICACIONES GENERALES").Bold().FontColor(Acento);

                columna.Item().PaddingTop(4).Text(_datos.Plan.ObservacionesGenerales!);
            });
    }

    // ==========================================
    // FORMATOS
    // ==========================================

    private static string? FormatearObjetivos(ObjetivosPlanNutricional? objetivos)
    {
        if (objetivos is null)
        {
            return null;
        }

        (decimal? Cantidad, string Unidad)[] valores =
        [
            (objetivos.Calorias, "kcal"),
            (objetivos.Proteinas, "g de proteínas"),
            (objetivos.Carbohidratos, "g de carbohidratos"),
            (objetivos.Grasas, "g de grasas")
        ];
        var definidos = valores.Where(v => v.Cantidad.HasValue)
            .Select(v => $"{FormatearNumero(v.Cantidad)} {v.Unidad}")
            .ToArray();
        return definidos.Length == 0 ? null : string.Join(" · ", definidos);
    }

    private static string FormatearNumero(decimal? numero)
    {
        if (!numero.HasValue)
        {
            return "—";
        }

        return numero.Value.ToString("0.##", CultureInfo.GetCultureInfo("es-AR"));
    }

    private static string FormatearFecha(DateOnly fecha)
    {
        return fecha.ToString("dd/MM/yyyy");
    }

    private static string FormatearUnidad(string unidad)
    {
        return unidad switch
        {
            "Gramos" => "g",
            "Mililitros" => "ml",
            "Unidad" => "u.",
            "Unidades" => "u.",
            _ => unidad,
        };
    }
}
