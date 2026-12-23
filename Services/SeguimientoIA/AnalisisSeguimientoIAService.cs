using System.Text;
using Microsoft.Extensions.Options;
using NutriApi.Configuracion;
using NutriApi.DTOs.SeguimientoSemanal;
using NutriApi.Services.InteligenciaArtificial;
using NutriApi.Services.SeguimientoSemanal;

namespace NutriApi.Services.SeguimientoIA;

internal sealed class AnalisisSeguimientoIAService(
    IResumenSeguimientoSemanalService resumenSemanal,
    [FromKeyedServices(SeguimientoIAOpciones.Seccion)] IProveedorIA proveedor,
    ControlConsumoSeguimientoIA consumo,
    IOptions<SeguimientoIAOpciones> opciones) : IAnalisisSeguimientoIAService
{
    public async Task<ResultadoAnalisisSeguimientoIA> AnalizarAsync(
        int nutricionistaId, int pacienteId, DateOnly? fecha, CancellationToken token)
    {
        var configuracion = opciones.Value;
        ResultadoSeguimientoSemanal<ResumenSeguimientoSemanalDto> resultado;
        try
        {
            resultado = await resumenSemanal.ObtenerParaAnalisisAsync(nutricionistaId, pacienteId, fecha, token);
        }
        catch (Exception ex) when (ControlConsumoSeguimientoIA.EsFalloPersistencia(ex))
        {
            return new(EstadoAnalisisSeguimientoIA.PersistenciaNoDisponible);
        }
        if (resultado.Datos is not { } resumen || !resultado.Exitoso)
        {
            return new(resultado.TipoError switch
            {
                TipoErrorSeguimientoSemanal.NoEncontrado => EstadoAnalisisSeguimientoIA.PacienteNoEncontrado,
                TipoErrorSeguimientoSemanal.Validacion => EstadoAnalisisSeguimientoIA.FechaInvalida,
                _ => EstadoAnalisisSeguimientoIA.ProveedorNoDisponible
            });
        }

        var contexto = ConstructorContextoSeguimientoIA.Crear(resumen);
        var codigos = contexto.Indicadores.Where(i => i.Actual.Disponible).Select(i => i.Codigo).ToArray();
        if (codigos.Length == 0)
        {
            return new(EstadoAnalisisSeguimientoIA.SinDatos);
        }

        // La huella histórica usa el contexto tipado, no el JSON de transporte.
        var esquema = PromptSeguimientoIA.CrearEsquema(codigos);
        var huella = HuellaConfirmacionIA.CalcularHash(new
        {
            VersionPrompt = PromptSeguimientoIA.Version,
            resumen.PeriodoAnalizado,
            resumen.PeriodoComparacion,
            Contexto = contexto,
            PromptSeguimientoIA.Instrucciones,
            EsquemaJson = esquema,
            Proveedor = "Groq",
            configuracion.Modelo,
            configuracion.MaxTokensSalida
        });

        var clave = new ClaveSolicitudSeguimientoIA(nutricionistaId, pacienteId, resumen.PeriodoAnalizado.Desde, huella);
        ReservaSeguimientoIA reserva;
        SolicitudProveedorIA solicitud;
        try
        {
            var existente = await consumo.BuscarCompatibleAsync(clave, token);
            if (existente is not null)
            {
                return existente;
            }

            if (!configuracion.Habilitada)
            {
                return new(EstadoAnalisisSeguimientoIA.Deshabilitado);
            }

            if (proveedor.DisponibilidadLocal != EstadoProveedorIA.Exito)
            {
                return new(EstadoAnalisisSeguimientoIA.ProveedorNoDisponible);
            }

            solicitud = PromptSeguimientoIA.Crear(contexto, esquema);
            if (Encoding.UTF8.GetByteCount(solicitud.Contexto) + Encoding.UTF8.GetByteCount(solicitud.Instrucciones)
                + Encoding.UTF8.GetByteCount(solicitud.EsquemaJson.GetRawText()) > configuracion.MaxBytesEntrada)
            {
                return new(EstadoAnalisisSeguimientoIA.ContextoDemasiadoGrande);
            }

            reserva = await consumo.ReservarAsync(clave, resumen.PeriodoAnalizado, resumen.PeriodoComparacion, token);
        }
        catch (Exception ex) when (ControlConsumoSeguimientoIA.EsFalloPersistencia(ex))
        {
            return new(EstadoAnalisisSeguimientoIA.PersistenciaNoDisponible);
        }

        if (reserva.OperacionId is not Guid id)
        {
            return new(reserva.Estado, reserva.Informe);
        }

        if (token.IsCancellationRequested)
        {
            await FinalizarAsync(id, EstadoAnalisisSeguimientoIA.ProveedorNoDisponible, incierta: false, cuenta: false);
            token.ThrowIfCancellationRequested();
        }

        ResultadoProveedorIA respuesta;
        using var plazo = CancellationTokenSource.CreateLinkedTokenSource(token);
        plazo.CancelAfter(TimeSpan.FromSeconds(configuracion.TimeoutSegundos));
        try
        {
            respuesta = await proveedor.GenerarAsync(solicitud, plazo.Token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            await FinalizarAsync(id, EstadoAnalisisSeguimientoIA.ProveedorNoDisponible, incierta: true);
            throw;
        }
        catch (OperationCanceledException) when (plazo.IsCancellationRequested)
        {
            return await FinalizarAsync(id, EstadoAnalisisSeguimientoIA.Timeout, incierta: true);
        }
        catch (Exception)
        {
            // Los errores de transporte de un proveedor pueden incluir credenciales o contenido clínico.
            return await FinalizarAsync(id, EstadoAnalisisSeguimientoIA.ProveedorNoDisponible, incierta: true);
        }

        if (!respuesta.Exitoso)
        {
            var estado = respuesta.Estado switch
            {
                EstadoProveedorIA.Deshabilitado => EstadoAnalisisSeguimientoIA.Deshabilitado,
                EstadoProveedorIA.LimiteAlcanzado => EstadoAnalisisSeguimientoIA.LimiteAlcanzado,
                EstadoProveedorIA.RespuestaInvalida => EstadoAnalisisSeguimientoIA.RespuestaInvalida,
                EstadoProveedorIA.Timeout => EstadoAnalisisSeguimientoIA.Timeout,
                _ => EstadoAnalisisSeguimientoIA.ProveedorNoDisponible
            };
            var cuenta = respuesta.SolicitudEnviada != false;
            var incierta = cuenta && estado is EstadoAnalisisSeguimientoIA.Timeout or EstadoAnalisisSeguimientoIA.ProveedorNoDisponible;
            return await FinalizarAsync(id, estado, incierta, cuenta);
        }

        var narrativa = ValidadorInformeSeguimientoIA.Leer(respuesta.Contenido, configuracion.MaxBytesSalida, codigos.ToHashSet(StringComparer.Ordinal));
        if (narrativa is null)
        {
            return await FinalizarAsync(id, EstadoAnalisisSeguimientoIA.RespuestaInvalida);
        }

        return await FinalizarAsync(id, EstadoAnalisisSeguimientoIA.Exito,
            contenido: new ContenidoInformeSeguimientoIA(resumen.PeriodoAnalizado, resumen.PeriodoComparacion, narrativa, contexto.Indicadores));
    }

    private async Task<ResultadoAnalisisSeguimientoIA> FinalizarAsync(Guid id, EstadoAnalisisSeguimientoIA estado,
        bool incierta = false, bool cuenta = true, ContenidoInformeSeguimientoIA? contenido = null)
    {
        // La cancelación HTTP no libera la reserva ni descarta un informe ya recibido.
        using var plazo = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            return await consumo.FinalizarAsync(id, estado, incierta, cuenta, contenido, plazo.Token);
        }
        catch (Exception ex) when (ControlConsumoSeguimientoIA.EsFalloPersistencia(ex) || ex is OperationCanceledException)
        {
            return new(EstadoAnalisisSeguimientoIA.PersistenciaNoDisponible);
        }
    }
}
