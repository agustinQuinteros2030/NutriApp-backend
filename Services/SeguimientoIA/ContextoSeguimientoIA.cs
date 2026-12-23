using NutriApi.DTOs.SeguimientoSemanal;
using NutriApp.Enums.Seguimiento;

namespace NutriApi.Services.SeguimientoIA;

internal sealed record PeriodoContextoSeguimientoIA(int DiasIncluidos, bool EsParcial, bool SemanaEnCurso);

internal sealed record DisponibilidadContextoSeguimientoIA(
    bool HistorialObjetivosPasos, bool ConsumoPorComida, bool HidratacionCuantitativa, bool RegistroTomasSuplementos);

internal sealed record ContextoSeguimientoIA(
    PeriodoContextoSeguimientoIA PeriodoAnalizado,
    PeriodoContextoSeguimientoIA PeriodoComparacion,
    IReadOnlyList<IndicadorInformeSeguimientoIADto> Indicadores,
    DisponibilidadContextoSeguimientoIA Disponibilidad
);

internal static class ConstructorContextoSeguimientoIA
{
    internal static ContextoSeguimientoIA Crear(ResumenSeguimientoSemanalDto resumen)
    {
        var indicadores = new List<IndicadorInformeSeguimientoIADto>
        {
            new("peso", Peso(resumen.Peso.Actual), Peso(resumen.Peso.Anterior),
                Valores(("pesoKg", resumen.Peso.VariacionAbsolutaKg), ("porcentaje", resumen.Peso.VariacionPorcentual))),
            new("pasos", Pasos(resumen.Pasos.Actual), Pasos(resumen.Pasos.Anterior),
                Valores(("total", resumen.Pasos.VariacionTotalPasos), ("promedioDiario", resumen.Pasos.VariacionPromedioDiario))),
            new("adherenciaDeclarada", Adherencia(resumen.Alimentacion.Actual), Adherencia(resumen.Alimentacion.Anterior)),
            new("hidratacionRegistrada", Hidratacion(resumen.Hidratacion.Actual), Hidratacion(resumen.Hidratacion.Anterior)),
            Bienestar("horasSueno", resumen.Bienestar.HorasSueno),
            Bienestar("calidadSueno", resumen.Bienestar.CalidadSueno),
            Bienestar("energia", resumen.Bienestar.Energia),
            Bienestar("estres", resumen.Bienestar.Estres),
            Bienestar("recuperacionFisica", resumen.Bienestar.RecuperacionFisica),
            Bienestar("rendimientoDeportivo", resumen.Bienestar.RendimientoDeportivo)
        };

        if (resumen.Disponibilidad.RegistroTomasSuplementos)
        {
            indicadores.Add(new("suplementacionRegistrada",
                Suplementacion(resumen.Suplementacion.Actual), Suplementacion(resumen.Suplementacion.Anterior)));
        }

        var actual = resumen.Antropometria.Actual;
        var anterior = resumen.Antropometria.Anterior;
        indicadores.AddRange([
            new("cintura", Perimetro(actual, m => m.CinturaCm, actual.DiasConCintura), Perimetro(anterior, m => m.CinturaCm, anterior.DiasConCintura)),
            new("cadera", Perimetro(actual, m => m.CaderaCm, actual.DiasConCadera), Perimetro(anterior, m => m.CaderaCm, anterior.DiasConCadera)),
            new("gemelo", Perimetro(actual, m => m.GemeloCm, actual.DiasConGemelo), Perimetro(anterior, m => m.GemeloCm, anterior.DiasConGemelo)),
            new("cuello", Perimetro(actual, m => m.CuelloCm, actual.DiasConCuello), Perimetro(anterior, m => m.CuelloCm, anterior.DiasConCuello))
        ]);

        var fuentes = resumen.Disponibilidad;
        return new ContextoSeguimientoIA(Periodo(resumen.PeriodoAnalizado), Periodo(resumen.PeriodoComparacion), indicadores,
            new(fuentes.HistorialObjetivosPasos, fuentes.ConsumoPorComida, fuentes.HidratacionCuantitativa, fuentes.RegistroTomasSuplementos));
    }

    private static PeriodoContextoSeguimientoIA Periodo(PeriodoResumenSeguimientoDto periodo) =>
        new(periodo.DiasIncluidos, periodo.EsParcial, periodo.SemanaEnCurso);

    private static DatosIndicadorSeguimientoIADto Peso(PesoPeriodoSeguimientoDto periodo) => new(periodo.DiasRegistrados > 0,
        Valores(("diasRegistrados", periodo.DiasRegistrados), ("primerPesoKg", periodo.PrimerPeso?.PesoKg),
            ("ultimoPesoKg", periodo.UltimoPeso?.PesoKg), ("promedioKg", periodo.PromedioKg)));

    private static DatosIndicadorSeguimientoIADto Pasos(PasosPeriodoSeguimientoDto periodo)
    {
        var valores = Valores(("diasRegistrados", periodo.DiasRegistrados), ("total", periodo.TotalPasos), ("promedioDiario", periodo.PromedioDiario),
            ("diasConObjetivoCumplido", periodo.DiasConObjetivoCumplido), ("diasConObjetivoVerificable", periodo.DiasRegistradosConObjetivoVerificable),
            ("porcentajeCumplimiento", periodo.PorcentajeCumplimiento));
        var indicador = new DatosIndicadorSeguimientoIADto(periodo.DiasRegistrados > 0, valores);
        var cumplimiento = periodo.Cumplimiento;
        if (cumplimiento is null || cumplimiento.DiasSinVigenciaHistorica == cumplimiento.Dias.Count)
        {
            // Los períodos sin evidencia conservan el contexto y la huella de los informes existentes.
            return indicador;
        }

        valores.Add("diasConObjetivoConocidoYHabilitado", cumplimiento.DiasConObjetivoConocidoYHabilitado);
        valores.Add("diasEvaluables", cumplimiento.DiasEvaluables);
        valores.Add("diasSinRegistro", cumplimiento.DiasSinRegistro);
        valores.Add("diasSinObjetivoHistoricoConocido", cumplimiento.DiasSinObjetivoHistoricoConocido);
        valores.Add("diasSinVigenciaHistorica", cumplimiento.DiasSinVigenciaHistorica);
        return indicador with
        {
            CumplimientoDiarioPasos = cumplimiento.Dias.Select((d, indice) => new CumplimientoDiarioPasosIADto(
                indice + 1, d.PasosRegistrados, d.ObjetivoPasos, d.SeguimientoHabilitado, d.CumplioObjetivo)).ToArray()
        };
    }

    private static DatosIndicadorSeguimientoIADto Adherencia(AlimentacionPeriodoSeguimientoDto periodo) => new(
        periodo.DiasConAdherenciaDeclarada > 0 || periodo.AdherenciaSemanalInformada is not null || periodo.ComidasRegistradas.HasValue,
        Valores(("diasDeclarados", periodo.DiasConAdherenciaDeclarada), ("diasCumplidosDeclarados", periodo.DiasConCumplimientoDeclarado),
            ("porcentajeDiasDeclaradosCumplidos", periodo.PorcentajeDiasDeclaradosCumplidos),
            ("puntajeSemanalSobreDiez", periodo.AdherenciaSemanalInformada?.PuntajeSobreDiez),
            ("comidasRegistradas", periodo.ComidasRegistradas), ("comidasCumplidas", periodo.ComidasCumplidas)));

    private static DatosIndicadorSeguimientoIADto Hidratacion(HidratacionPeriodoSeguimientoDto periodo)
    {
        // Solo las etiquetas del enum pueden salir del servicio, incluso si el origen cambia en el futuro.
        var categoria = periodo.CumplimientoSemanalInformado?.Categoria;
        var etiqueta = Enum.TryParse<CumplimientoHidratacionSemanal>(categoria, out var valor)
            && Enum.IsDefined(valor) && valor.ToString() == categoria ? categoria : null;
        var valores = Valores(("diasConConsumoMedido", periodo.DiasConConsumoMedido), ("promedioMililitrosConsumidos", periodo.PromedioMililitrosConsumidos));
        if (periodo.ConsumoEfectivo is { DiasConInformacion: > 0 } agua)
        {
            valores.Add("totalMililitros", agua.TotalMililitros);
            valores.Add("diasEvaluables", agua.DiasEvaluables);
            valores.Add("diasConObjetivoAlcanzado", agua.DiasConObjetivoAlcanzado);
            valores.Add("porcentajeCumplimiento", agua.PorcentajeCumplimiento);
        }
        return new DatosIndicadorSeguimientoIADto(etiqueta is not null || periodo.DiasConConsumoMedido > 0, valores, etiqueta);
    }

    private static DatosIndicadorSeguimientoIADto Suplementacion(SuplementacionPeriodoSeguimientoDto periodo)
    {
        var valores = Valores(("tomasRegistradas", periodo.TomasRegistradas), ("porcentajeCumplimiento", periodo.PorcentajeCumplimiento));
        if (periodo.Ejecucion is { TomasPrevistasConocidas: > 0 } tomas)
        {
            valores.Add("tomasPrevistasConocidas", tomas.TomasPrevistasConocidas);
            valores.Add("tomasRealizadas", tomas.TomasRealizadas);
            valores.Add("tomasOmitidas", tomas.TomasOmitidas);
            valores.Add("tomasSinInformar", tomas.TomasSinInformar);
            valores.Add("tomasEvaluables", tomas.TomasEvaluables);
            valores.Add("porcentajeCobertura", tomas.PorcentajeCobertura);
        }
        return new DatosIndicadorSeguimientoIADto(periodo.TomasRegistradas is > 0, valores);
    }

    private static IndicadorInformeSeguimientoIADto Bienestar(string codigo, ComparacionIndicadorBienestarDto indicador) => new(codigo,
        new(indicador.Actual.DiasRegistrados > 0, Valores(("diasRegistrados", indicador.Actual.DiasRegistrados), ("promedio", indicador.Actual.Promedio))),
        new(indicador.Anterior.DiasRegistrados > 0, Valores(("diasRegistrados", indicador.Anterior.DiasRegistrados), ("promedio", indicador.Anterior.Promedio))),
        Valores(("promedio", indicador.VariacionPromedio)));

    private static DatosIndicadorSeguimientoIADto Perimetro(
        AntropometriaPeriodoSeguimientoDto periodo, Func<MedicionAntropometricaSeguimientoDto, decimal?> medida, int dias)
    {
        // Los registros diarios del resumen ya vienen ordenados por fecha.
        decimal? primera = null, ultima = null;
        foreach (var registro in periodo.Mediciones)
        {
            if (medida(registro) is not decimal valor)
                continue;
            primera ??= valor;
            ultima = valor;
        }
        return new DatosIndicadorSeguimientoIADto(dias > 0,
            Valores(("diasRegistrados", dias), ("primeraMedicionCm", primera), ("ultimaMedicionCm", ultima)));
    }

    private static Dictionary<string, decimal?> Valores(params (string Nombre, decimal? Valor)[] valores) =>
        valores.ToDictionary(v => v.Nombre, v => v.Valor, StringComparer.Ordinal);
}
