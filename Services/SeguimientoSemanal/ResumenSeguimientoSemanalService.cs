using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.RegistroDiario;
using NutriApi.DTOs.SeguimientoSemanal;
using NutriApi.Services.RegistroDiario;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Enums.Seguimiento;
using NutriApp.Models.Seguimiento;
using static NutriApi.Services.RegistroDiario.PesoRegistrado;
using static NutriApi.Utilidades.CalendarioSeguimiento;

namespace NutriApi.Services.SeguimientoSemanal;

public sealed class ResumenSeguimientoSemanalService(NutriAppDbContext context, TimeProvider reloj)
    : IResumenSeguimientoSemanalService
{
    public Task<ResultadoSeguimientoSemanal<ResumenSeguimientoSemanalDto>> ObtenerAsync(
        int nutricionistaId, int pacienteId, DateOnly? fecha, CancellationToken token) =>
        ConsultarAsync(nutricionistaId, pacienteId, fecha, incluirPlanActual: true, token);

    Task<ResultadoSeguimientoSemanal<ResumenSeguimientoSemanalDto>> IResumenSeguimientoSemanalService.ObtenerParaAnalisisAsync(
        int nutricionistaId, int pacienteId, DateOnly? fecha, CancellationToken token) =>
        ConsultarAsync(nutricionistaId, pacienteId, fecha, incluirPlanActual: false, token);

    private async Task<ResultadoSeguimientoSemanal<ResumenSeguimientoSemanalDto>> ConsultarAsync(
        int nutricionistaId, int pacienteId, DateOnly? fecha, bool incluirPlanActual, CancellationToken token)
    {
        var hoy = FechaLocal(reloj.GetUtcNow().UtcDateTime);
        var referencia = fecha ?? hoy;
        if (referencia > hoy || referencia.DayNumber < 7)
        {
            return new()
            {
                TipoError = TipoErrorSeguimientoSemanal.Validacion,
                Error = "Indicá una fecha válida que permita comparar con la semana anterior y que no sea futura."
            };
        }

        if (!await context.Pacientes.AsNoTracking().AnyAsync(
            p => p.Id == pacienteId && p.NutricionistaId == nutricionistaId, token))
        {
            return new() { TipoError = TipoErrorSeguimientoSemanal.NoEncontrado, Error = "Paciente no encontrado." };
        }

        var (lunes, domingo) = LimitesSemanaSeguimiento(referencia);
        var hasta = domingo > hoy ? hoy : domingo;
        var actual = new PeriodoResumenSeguimientoDto(lunes, hasta, domingo, DiaIso(hasta), hasta < domingo, hoy <= domingo);
        var anterior = new PeriodoResumenSeguimientoDto(
            lunes.AddDays(-7), hasta.AddDays(-7), domingo.AddDays(-7), actual.DiasIncluidos, actual.EsParcial, false);

        var diarios = await context.RegistrosDiariosPacientes.AsNoTracking()
            .Where(r => r.PacienteId == pacienteId
                && (r.Fecha >= anterior.Desde && r.Fecha <= anterior.Hasta || r.Fecha >= actual.Desde && r.Fecha <= actual.Hasta))
            .OrderBy(r => r.Fecha)
            .Select(r => new DiarioProyectado(r.Fecha, r.PesoKg, r.CumplioPlan,
                r.HorasSueno, r.CalidadSueno, r.Energia, r.Estres, r.RecuperacionFisica, r.RendimientoDeportivo,
                r.CinturaCm, r.CaderaCm, r.GemeloCm, r.CuelloCm))
            .ToListAsync(token);

        var inicioAnteriorUtc = InicioDiaUtc(anterior.Desde);
        var finAnteriorUtc = InicioDiaUtc(anterior.Hasta.AddDays(1));
        var inicioActualUtc = InicioDiaUtc(actual.Desde);
        var finActualUtc = InicioDiaUtc(actual.Hasta.AddDays(1));
        var formularios = await context.SeguimientosSemanalesPacientes.AsNoTracking()
            .Where(r => r.PacienteId == pacienteId && (r.FechaRespuesta >= inicioAnteriorUtc && r.FechaRespuesta < finAnteriorUtc
                || r.FechaRespuesta >= inicioActualUtc && r.FechaRespuesta < finActualUtc))
            .OrderByDescending(r => r.FechaRespuesta)
            .ThenByDescending(r => r.Id)
            .Select(r => new FormularioProyectado(r.FechaInicioSemana, r.FechaRespuesta,
                r.PesoActual, r.Adherencia, r.CumplimientoHidratacion))
            .ToListAsync(token);

        var pasos = await context.RegistrosPasosPacientes.AsNoTracking()
            .Where(r => r.PacienteId == pacienteId
                && (r.Fecha >= anterior.Desde && r.Fecha <= anterior.Hasta || r.Fecha >= actual.Desde && r.Fecha <= actual.Hasta))
            .Select(r => new { r.Fecha, r.Pasos })
            .ToDictionaryAsync(r => r.Fecha, r => r.Pasos, token);
        var vigencias = await VigenciasObjetivosPasos.LeerAsync(context, pacienteId, anterior.Desde, actual.Hasta, incluirSiguiente: false, token);
        var complementos = await LecturaComplementosSeguimiento.LeerAsync(context, pacienteId, anterior.Desde, actual.Hasta, token);

        // La IA solo utiliza las vigencias históricas y los registros del período.
        var objetivoPasos = !incluirPlanActual ? null : await context.ConfiguracionesSeguimientoDiarioPacientes.AsNoTracking()
            .Where(c => c.PacienteId == pacienteId)
            .Select(c => c.ObjetivoDiarioPasos)
            .SingleOrDefaultAsync(token);

        // El plan activo es una referencia de la consulta. El modelo permite editarlo sin guardar valores históricos.
        var planActivo = !incluirPlanActual ? null : await context.Dietas.AsNoTracking()
            .Where(d => d.PacienteId == pacienteId && d.Estado == EstadoDieta.Activa)
            .OrderByDescending(d => d.Version).ThenByDescending(d => d.Id)
            .Select(d => new
            {
                d.FechaInicio, d.FechaFin, d.ObjetivoCalorias, d.ObjetivoProteinas, d.ObjetivoCarbohidratos, d.ObjetivoGrasas,
                CantidadComidas = d.Comidas.Count,
                CantidadSuplementos = context.ItemsSuplementacion.Count(i => i.SuplementacionDieta.DietaId == d.Id),
                MililitrosDiarios = d.Hidratacion == null ? null : d.Hidratacion.MililitrosDiarios,
                VasosDiarios = d.Hidratacion == null ? null : d.Hidratacion.VasosDiarios
            })
            .FirstOrDefaultAsync(token);

        var diariosActuales = diarios.Where(d => Contiene(actual, d.Fecha)).ToArray();
        var diariosAnteriores = diarios.Where(d => Contiene(anterior, d.Fecha)).ToArray();
        var formulariosActuales = formularios.Where(r => Contiene(actual, FechaLocal(r.FechaRespuestaUtc))).ToArray();
        var formulariosAnteriores = formularios.Where(r => Contiene(anterior, FechaLocal(r.FechaRespuestaUtc))).ToArray();
        var formularioActual = formulariosActuales.FirstOrDefault(r => r.FechaInicioSemana == actual.Desde);
        var formularioAnterior = formulariosAnteriores.FirstOrDefault(r => r.FechaInicioSemana == anterior.Desde);

        var pesoActual = ResumirPeso(diariosActuales, formulariosActuales);
        var pesoAnterior = ResumirPeso(diariosAnteriores, formulariosAnteriores);
        var pasosActuales = ResumirPasos(actual, pasos, vigencias);
        var pasosAnteriores = ResumirPasos(anterior, pasos, vigencias);
        var variacionPeso = pesoActual.PromedioKg - pesoAnterior.PromedioKg;
        var aguaActual = LecturaComplementosSeguimiento.ResumirHidratacion(complementos.Hidratacion.Where(d => Contiene(actual, d.Fecha)));
        var aguaAnterior = LecturaComplementosSeguimiento.ResumirHidratacion(complementos.Hidratacion.Where(d => Contiene(anterior, d.Fecha)));
        var tomasActuales = LecturaComplementosSeguimiento.ResumirSuplementacion(complementos.Suplementacion.Where(d => Contiene(actual, d.Fecha)));
        var tomasAnteriores = LecturaComplementosSeguimiento.ResumirSuplementacion(complementos.Suplementacion.Where(d => Contiene(anterior, d.Fecha)));

        return new()
        {
            Exitoso = true,
            Datos = new ResumenSeguimientoSemanalDto(
                hoy, actual, anterior,
                new ComparacionPesoSeguimientoDto(
                    pesoActual with { PromedioKg = Redondear(pesoActual.PromedioKg) },
                    pesoAnterior with { PromedioKg = Redondear(pesoAnterior.PromedioKg) },
                    Redondear(variacionPeso),
                    pesoAnterior.PromedioKg is > 0 ? Redondear(100m * variacionPeso / pesoAnterior.PromedioKg) : null),
                new ComparacionPasosSeguimientoDto(
                    pasosActuales with { PromedioDiario = Redondear(pasosActuales.PromedioDiario) },
                    pasosAnteriores with { PromedioDiario = Redondear(pasosAnteriores.PromedioDiario) },
                    objetivoPasos, pasosActuales.TotalPasos - pasosAnteriores.TotalPasos,
                    Redondear(pasosActuales.PromedioDiario - pasosAnteriores.PromedioDiario)),
                new ComparacionAlimentacionSeguimientoDto(
                    ResumirAlimentacion(diariosActuales, formularioActual), ResumirAlimentacion(diariosAnteriores, formularioAnterior),
                    planActivo is null ? null : new PlanNutricionalActualSeguimientoDto(planActivo.FechaInicio, planActivo.FechaFin,
                        planActivo.CantidadComidas, planActivo.ObjetivoCalorias, planActivo.ObjetivoProteinas,
                        planActivo.ObjetivoCarbohidratos, planActivo.ObjetivoGrasas)),
                new ComparacionHidratacionSeguimientoDto(
                    ResumirHidratacion(formularioActual, aguaActual), ResumirHidratacion(formularioAnterior, aguaAnterior),
                    planActivo is null || (planActivo.MililitrosDiarios is null && planActivo.VasosDiarios is null)
                        ? null : new ObjetivoHidratacionActualSeguimientoDto(planActivo.MililitrosDiarios, planActivo.VasosDiarios)),
                new ComparacionSuplementacionSeguimientoDto(ResumirSuplementacion(tomasActuales), ResumirSuplementacion(tomasAnteriores),
                    planActivo?.CantidadSuplementos),
                ResumirBienestar(diariosActuales, diariosAnteriores),
                new ComparacionAntropometriaSeguimientoDto(ResumirAntropometria(diariosActuales), ResumirAntropometria(diariosAnteriores)),
                new DisponibilidadResumenSeguimientoDto(HistorialObjetivosPasos: vigencias.Count > 0, ConsumoPorComida: false,
                    HidratacionCuantitativa: aguaActual.DiasConInformacion > 0 || aguaAnterior.DiasConInformacion > 0,
                    RegistroTomasSuplementos: tomasActuales.TomasPrevistasConocidas > 0 || tomasAnteriores.TomasPrevistasConocidas > 0)
            )
        };
    }

    private static bool Contiene(PeriodoResumenSeguimientoDto periodo, DateOnly fecha) =>
        fecha >= periodo.Desde && fecha <= periodo.Hasta;

    private static PesoPeriodoSeguimientoDto ResumirPeso(
        IReadOnlyList<DiarioProyectado> diarios, IReadOnlyList<FormularioProyectado> formularios)
    {
        var pesos = CombinarPesosPorFecha(
            diarios.Where(d => d.PesoKg is > 0).Select(d => new PesoDiarioDto(d.Fecha, d.PesoKg!.Value, OrigenRegistroDiario)),
            formularios.Where(r => r.PesoKg > 0).Select(r =>
                new PesoDiarioDto(FechaLocal(r.FechaRespuestaUtc), r.PesoKg, OrigenSeguimientoSemanal)));

        return new PesoPeriodoSeguimientoDto(pesos.FirstOrDefault(), pesos.LastOrDefault(),
            pesos.Average(p => (decimal?)p.PesoKg), pesos.Length);
    }

    private static PasosPeriodoSeguimientoDto ResumirPasos(PeriodoResumenSeguimientoDto periodo,
        IReadOnlyDictionary<DateOnly, int> pasos, IReadOnlyList<HistorialObjetivoPasos> vigencias)
    {
        var (total, promedio, cumplimiento) = VigenciasObjetivosPasos.Resumir(periodo.Desde, periodo.Hasta, pasos, vigencias);
        return new PasosPeriodoSeguimientoDto(total, promedio, cumplimiento.DiasRegistrados,
            cumplimiento.DiasEvaluables == 0 ? null : cumplimiento.DiasCumplidos,
            cumplimiento.DiasEvaluables, cumplimiento.PorcentajeCumplimiento)
        {
            Cumplimiento = cumplimiento
        };
    }

    private static AlimentacionPeriodoSeguimientoDto ResumirAlimentacion(
        IReadOnlyList<DiarioProyectado> diarios, FormularioProyectado? formulario)
    {
        var diasDeclarados = diarios.Count(d => d.CumplioPlan.HasValue);
        var diasCumplidos = diarios.Count(d => d.CumplioPlan == true);
        return new AlimentacionPeriodoSeguimientoDto(diasDeclarados, diasCumplidos,
            diasDeclarados == 0 ? null : Redondear(100m * diasCumplidos / diasDeclarados),
            formulario?.Adherencia is >= 1 and <= 10
                ? new AdherenciaSemanalInformadaDto(FechaLocal(formulario.FechaRespuestaUtc), formulario.Adherencia) : null,
            null, null);
    }

    private static HidratacionPeriodoSeguimientoDto ResumirHidratacion(FormularioProyectado? formulario, HidratacionEfectivaDto agua) => new(
        formulario is not null && Enum.IsDefined(formulario.CumplimientoHidratacion)
            ? new HidratacionSemanalInformadaDto(FechaLocal(formulario.FechaRespuestaUtc), formulario.CumplimientoHidratacion.ToString())
            : null,
        agua.DiasConInformacion, agua.PromedioMililitrosConsumidos) { ConsumoEfectivo = agua };

    private static SuplementacionPeriodoSeguimientoDto ResumirSuplementacion(SuplementacionEfectivaDto tomas) =>
        new(tomas.TomasPrevistasConocidas == 0 ? null : tomas.TomasEvaluables, tomas.PorcentajeCumplimiento) { Ejecucion = tomas };

    private static ComparacionBienestarSeguimientoDto ResumirBienestar(
        IReadOnlyList<DiarioProyectado> actual, IReadOnlyList<DiarioProyectado> anterior)
    {
        ComparacionIndicadorBienestarDto Comparar(Func<DiarioProyectado, decimal?> selector)
        {
            var promedioActual = actual.Average(selector);
            var promedioAnterior = anterior.Average(selector);
            return new ComparacionIndicadorBienestarDto(
                new IndicadorBienestarPeriodoDto(Redondear(promedioActual), actual.Count(d => selector(d).HasValue)),
                new IndicadorBienestarPeriodoDto(Redondear(promedioAnterior), anterior.Count(d => selector(d).HasValue)),
                Redondear(promedioActual - promedioAnterior));
        }

        return new ComparacionBienestarSeguimientoDto(Comparar(d => d.HorasSueno), Comparar(d => d.CalidadSueno),
            Comparar(d => d.Energia), Comparar(d => d.Estres), Comparar(d => d.RecuperacionFisica), Comparar(d => d.RendimientoDeportivo));
    }

    private static AntropometriaPeriodoSeguimientoDto ResumirAntropometria(IReadOnlyList<DiarioProyectado> diarios)
    {
        var mediciones = diarios.Where(d => d.CinturaCm.HasValue || d.CaderaCm.HasValue || d.GemeloCm.HasValue || d.CuelloCm.HasValue)
            .Select(d => new MedicionAntropometricaSeguimientoDto(d.Fecha, d.CinturaCm, d.CaderaCm, d.GemeloCm, d.CuelloCm))
            .ToArray();
        return new AntropometriaPeriodoSeguimientoDto(mediciones, mediciones.Count(m => m.CinturaCm.HasValue),
            mediciones.Count(m => m.CaderaCm.HasValue), mediciones.Count(m => m.GemeloCm.HasValue), mediciones.Count(m => m.CuelloCm.HasValue));
    }

    private static decimal? Redondear(decimal? valor) => valor.HasValue ? Math.Round(valor.Value, 2) : null;

    private sealed record DiarioProyectado(DateOnly Fecha, decimal? PesoKg, bool? CumplioPlan,
        decimal? HorasSueno, int? CalidadSueno, int? Energia, int? Estres, int? RecuperacionFisica, int? RendimientoDeportivo,
        decimal? CinturaCm, decimal? CaderaCm, decimal? GemeloCm, decimal? CuelloCm);

    private sealed record FormularioProyectado(DateOnly FechaInicioSemana, DateTime FechaRespuestaUtc,
        decimal PesoKg, int Adherencia, CumplimientoHidratacionSemanal CumplimientoHidratacion);
}
