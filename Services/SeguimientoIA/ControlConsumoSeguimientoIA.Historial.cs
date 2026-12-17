using System.Data.Common;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.SeguimientoSemanal;
using NutriApi.Services.InteligenciaArtificial;
using NutriApi.Utilidades;
using NutriApp.Models.InteligenciaArtificial;

namespace NutriApi.Services.SeguimientoIA;

internal sealed partial class ControlConsumoSeguimientoIA
{
    public async Task<ResultadoConsultaSeguimientoIA<HistorialSeguimientoIADto>> ListarAsync(int nutricionistaId, int pacienteId,
        DateOnly? desde, DateOnly? hasta, int pagina, int tamanoPagina, CancellationToken token)
    {
        var desplazamiento = (pagina - 1L) * tamanoPagina;
        if (pagina < 1 || tamanoPagina is < 1 or > 100 || desplazamiento > int.MaxValue
            || desde > hasta || hasta == DateOnly.MaxValue)
        {
            return new(EstadoAnalisisSeguimientoIA.FiltrosInvalidos);
        }

        try
        {
            if (!await PerteneceAsync(nutricionistaId, pacienteId, token))
            {
                return new(EstadoAnalisisSeguimientoIA.PacienteNoEncontrado);
            }

            var consulta = InformesAutorizados(nutricionistaId, pacienteId);
            if (desde is { } inicio)
            {
                var desdeUtc = CalendarioSeguimiento.InicioDiaUtc(inicio);
                consulta = consulta.Where(o => o.FechaFinalizacionUtc >= desdeUtc);
            }
            if (hasta is { } fin)
            {
                var hastaExclusivoUtc = CalendarioSeguimiento.InicioDiaUtc(fin.AddDays(1));
                consulta = consulta.Where(o => o.FechaFinalizacionUtc < hastaExclusivoUtc);
            }

            var total = await consulta.LongCountAsync(token);
            var informes = await consulta.OrderByDescending(o => o.FechaFinalizacionUtc).ThenByDescending(o => o.Id)
                .Skip((int)desplazamiento).Take(tamanoPagina)
                .Select(o => new InformeSeguimientoIAListadoDto(o.Id, o.InicioSemana, o.HastaAnalizado, o.DesdeComparacion,
                    o.HastaComparacion, o.FechaFinalizacionUtc!.Value, o.VersionSemana!.Value, o.VersionPrompt, o.Modelo))
                .ToListAsync(token);
            return new(EstadoAnalisisSeguimientoIA.Exito, new HistorialSeguimientoIADto(pagina, tamanoPagina, total, informes));
        }
        catch (Exception ex) when (EsFalloPersistencia(ex))
        {
            return new(EstadoAnalisisSeguimientoIA.PersistenciaNoDisponible);
        }
    }

    public async Task<ResultadoAnalisisSeguimientoIA> ObtenerAsync(int nutricionistaId, int pacienteId, Guid informeId, CancellationToken token)
    {
        try
        {
            var fila = await InformesAutorizados(nutricionistaId, pacienteId).SingleOrDefaultAsync(o => o.Id == informeId, token);
            return fila is null ? new(EstadoAnalisisSeguimientoIA.InformeNoEncontrado) : LeerInforme(fila, reutilizado: false);
        }
        catch (Exception ex) when (EsFalloPersistencia(ex))
        {
            return new(EstadoAnalisisSeguimientoIA.PersistenciaNoDisponible);
        }
    }

    public async Task<ResultadoConsultaSeguimientoIA<ConsumoSeguimientoIADto>> ObtenerConsumoAsync(int nutricionistaId, CancellationToken token)
    {
        try
        {
            var (inicioDia, inicioMes) = InicioVentanas(await ObtenerUtcAsync(token));
            var contadores = await ContarConsumoAsync(nutricionistaId, inicioDia, inicioMes, token);
            var configuracion = opciones.Value;
            var limites = configuracion.Consumo;
            var disponible = PoliticaConsumoIA.Evaluar(contadores, limites) == EstadoReservaConsumoIA.Aceptada;
            return new(EstadoAnalisisSeguimientoIA.Exito, new ConsumoSeguimientoIADto(configuracion.Habilitada, disponible,
                Ventana(limites.LimiteDiarioNutricionista, contadores.DiarioNutricionista, inicioDia.AddDays(1)),
                Ventana(limites.LimiteMensualNutricionista, contadores.MensualNutricionista, inicioMes.AddMonths(1))));
        }
        catch (Exception ex) when (EsFalloPersistencia(ex))
        {
            return new(EstadoAnalisisSeguimientoIA.PersistenciaNoDisponible);
        }
    }

    private IQueryable<OperacionSeguimientoIA> InformesAutorizados(int nutricionistaId, int pacienteId) =>
        context.OperacionesSeguimientoIA.AsNoTracking().Where(o => o.NutricionistaId == nutricionistaId
            && o.PacienteId == pacienteId && o.Estado == EstadoOperacionSeguimientoIA.Completada
            && context.Pacientes.Any(p => p.Id == o.PacienteId && p.NutricionistaId == nutricionistaId));

    private Task<bool> PerteneceAsync(int nutricionistaId, int pacienteId, CancellationToken token) =>
        context.Pacientes.AsNoTracking().AnyAsync(p => p.Id == pacienteId && p.NutricionistaId == nutricionistaId, token);

    private static VentanaConsumoSeguimientoIADto Ventana(int limite, int consumido, DateTime renovacion) =>
        new(limite, consumido, Math.Max(limite - consumido, 0), renovacion);

    private static ResultadoAnalisisSeguimientoIA LeerInforme(OperacionSeguimientoIA fila, bool reutilizado)
    {
        try
        {
            var contenido = fila.InformeJson is { } json ? JsonSerializer.Deserialize<ContenidoInformeSeguimientoIA>(json, JsonInforme) : null;
            return contenido is null || fila.FechaFinalizacionUtc is null || fila.VersionSemana is null
                ? new(EstadoAnalisisSeguimientoIA.PersistenciaNoDisponible) : PublicarInforme(fila, contenido, reutilizado);
        }
        catch (JsonException)
        {
            return new(EstadoAnalisisSeguimientoIA.PersistenciaNoDisponible);
        }
    }

    private static ResultadoAnalisisSeguimientoIA PublicarInforme(
        OperacionSeguimientoIA fila, ContenidoInformeSeguimientoIA contenido, bool reutilizado)
    {
        var narrativa = contenido.Narrativa;
        return new(EstadoAnalisisSeguimientoIA.Exito, new InformeSeguimientoSemanalIADto(
            contenido.PeriodoAnalizado, contenido.PeriodoComparacion, fila.VersionPrompt, fila.HuellaContexto,
            narrativa.ResumenGeneral, narrativa.IndicadoresResumen, narrativa.Evolucion, narrativa.AspectosPositivos,
            narrativa.AspectosParaRevisar, narrativa.PreguntasSugeridas, narrativa.Limitaciones, contenido.Indicadores)
        {
            InformeId = fila.Id, FechaGeneracion = fila.FechaFinalizacionUtc!.Value, VersionSemana = fila.VersionSemana!.Value, Reutilizado = reutilizado
        });
    }

    internal static bool EsFalloPersistencia(Exception ex) => ex is DbException or DbUpdateException or TimeoutException
        or Microsoft.EntityFrameworkCore.Storage.RetryLimitExceededException;
}
