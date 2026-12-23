using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using NutriApi.Configuracion;
using NutriApi.DTOs.InteligenciaArtificial;
using NutriApp.Data;
using NutriApp.Models.InteligenciaArtificial;

namespace NutriApi.Services.InteligenciaArtificial;

public sealed class GeneracionNutricionalProtegidaService
{
    private readonly NutriAppDbContext _context;

    private readonly GeneracionNutricionalService _generador;

    private readonly ControlConsumoIAService _controlConsumo;

    private readonly InteligenciaArtificialOpciones _opciones;

    public GeneracionNutricionalProtegidaService(
        NutriAppDbContext context,

        GeneracionNutricionalService generador,

        ControlConsumoIAService controlConsumo,

        IOptions<InteligenciaArtificialOpciones> opciones
    )
    {
        _context = context;

        _generador = generador;

        _controlConsumo = controlConsumo;

        _opciones = opciones.Value;
    }

    // ==========================================
    // GENERAR CON CONTROL DE CONSUMO
    // ==========================================

    public async Task<ResultadoGeneracionIADto> GenerarAsync(
        int nutricionistaId,

        int pacienteId,

        Guid claveIdempotencia,

        GenerarDietaIADto dto,

        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        // ======================================
        // VERIFICAR FUNCIONALIDAD
        // ======================================

        if (!_opciones.Habilitada)
        {
            return Error(
                EstadoGeneracionIA.Deshabilitada,

                "La inteligencia artificial "
                + "está deshabilitada."
            );
        }

        // ======================================
        // VALIDAR IDENTIFICADORES
        // ======================================

        if (nutricionistaId <= 0

            || pacienteId <= 0

            || claveIdempotencia == Guid.Empty)
        {
            return Error(
                EstadoGeneracionIA.SolicitudInvalida,

                "Los identificadores de la solicitud "
                + "no son válidos."
            );
        }

        // ======================================
        // VALIDAR SOLICITUD
        // ======================================

        var errorSolicitud =
            GeneracionNutricionalService
                .ValidarSolicitud(dto);

        if (errorSolicitud is not null)
        {
            return Error(
                EstadoGeneracionIA.SolicitudInvalida,

                errorSolicitud
            );
        }

        // Limitar listas antes de serializar
        // la solicitud para calcular su hash.

        if (
            dto.AlimentosPermitidosIds?.Length
                > ConstructorContextoNutricional.MaxAlimentos

            || dto.AlimentosObligatoriosIds?.Length
                > ConstructorContextoNutricional.MaxAlimentos

            || dto.AlimentosExcluidosIds?.Length
                > ConstructorContextoNutricional.MaxAlimentos
        )
        {
            return Error(
                EstadoGeneracionIA.SolicitudInvalida,

                "La selección de alimentos supera "
                + "el máximo permitido."
            );
        }

        // ======================================
        // VALIDAR PERTENENCIA DEL PACIENTE
        // ======================================

        var pacientePertenece =
            await _context.Pacientes
                .AsNoTracking()
                .AnyAsync(
                    p =>
                        p.Id == pacienteId

                        && p.NutricionistaId
                            == nutricionistaId,

                    cancellationToken
                );

        if (!pacientePertenece)
        {
            return Error(
                EstadoGeneracionIA.PacienteNoEncontrado,

                "Paciente no encontrado."
            );
        }

        // Sin credencial no habrá envío ni debe reservarse consumo.
        if (_generador.DisponibilidadLocal != EstadoProveedorIA.Exito)
        {
            return Error(
                EstadoGeneracionIA.ProveedorNoDisponible,
                "El servicio de generación de dietas no está disponible."
            );
        }

        // ======================================
        // CALCULAR HASH DE SOLICITUD
        // ======================================

        var hashSolicitud = CalcularHashSolicitud(
            pacienteId,

            dto
        );

        // ======================================
        // RESERVAR CONSUMO
        // ======================================

        var reserva =
     await _controlConsumo.ReservarAsync(
         nutricionistaId,

         pacienteId,

         claveIdempotencia,

         hashSolicitud,

         cancellationToken
     );
        if (!reserva.Aceptada)
        {
            return MapearReservaRechazada(
                reserva
            );
        }

        var operacionId =
            reserva.OperacionId!.Value;

        // ======================================
        // GENERAR PROPUESTA
        // ======================================

        try
        {
            var resultado =
                await _generador.GenerarAsync(
                    nutricionistaId,

                    pacienteId,

                    dto,

                    cancellationToken
                );

            var estadoOperacion =
                ObtenerEstadoOperacion(resultado);

            string? hashPropuesta = null;

            string? hashCatalogo = null;

            if (resultado.Exitoso)
            {
                hashPropuesta =
                    HuellaConfirmacionIA.CalcularPropuesta(
                        resultado.Propuesta!.Dieta
                    );

                hashCatalogo =
                    resultado.Propuesta.HuellaCatalogo;
            }

            var finalizada =
                await _controlConsumo.FinalizarAsync(
                    operacionId,

                    nutricionistaId,

                    estadoOperacion,

                    resultado.TokensEntrada,

                    resultado.TokensSalida,

                    hashPropuesta,

                    hashCatalogo
                );

            if (!finalizada && resultado.Exitoso)
            {
                return new ResultadoGeneracionIADto(
                    EstadoGeneracionIA.ControlConsumoNoDisponible,

                    Error:
                        "No se pudo registrar la propuesta "
                        + "de manera segura.",

                    TokensEntrada:
                        resultado.TokensEntrada,

                    TokensSalida:
                        resultado.TokensSalida,

                    OperacionId:
                        operacionId
                );
            }

            return resultado with
            {
                OperacionId = operacionId
            };
        }
        catch (OperationCanceledException)
        {
            await _controlConsumo.FinalizarAsync(
                operacionId,

                nutricionistaId,

                EstadoOperacionGeneracionIA.Incierta,

                null,

                null
            );

            throw;
        }
        catch
        {
            await _controlConsumo.FinalizarAsync(
                operacionId,

                nutricionistaId,

                EstadoOperacionGeneracionIA.Incierta,

                null,

                null
            );

            throw;
        }
    }

    // ==========================================
    // HASH DE SOLICITUD
    // ==========================================

    public static string CalcularHashSolicitud(
        int pacienteId,

        GenerarDietaIADto dto
    )
    {
        var bytes =
            JsonSerializer.SerializeToUtf8Bytes(
                new
                {
                    version = 1,

                    pacienteId,

                    solicitud = dto
                }
            );

        var hash = SHA256.HashData(bytes);

        return Convert.ToHexString(hash);
    }

    // ==========================================
    // ESTADO FINAL DE LA OPERACION
    // ==========================================

    private static EstadoOperacionGeneracionIA
        ObtenerEstadoOperacion(
            ResultadoGeneracionIADto resultado
        )
    {
        if (resultado.Exitoso)
        {
            return EstadoOperacionGeneracionIA
                .Completada;
        }

        return resultado.Estado switch
        {
            EstadoGeneracionIA.Timeout
                => EstadoOperacionGeneracionIA.Incierta,

            EstadoGeneracionIA.ProveedorNoDisponible
                => EstadoOperacionGeneracionIA.Incierta,

            _ => EstadoOperacionGeneracionIA.Fallida
        };
    }

    // ==========================================
    // MAPEAR RESERVA RECHAZADA
    // ==========================================

    private static ResultadoGeneracionIADto
        MapearReservaRechazada(
            ReservaConsumoIA reserva
        )
    {
        var estado = reserva.Estado switch
        {
            EstadoReservaConsumoIA.SolicitudRepetida
                => EstadoGeneracionIA.SolicitudRepetida,

            EstadoReservaConsumoIA.ConflictoIdempotencia
                => EstadoGeneracionIA.ConflictoIdempotencia,

            EstadoReservaConsumoIA.GeneracionEnCurso
                => EstadoGeneracionIA.GeneracionEnCurso,

            EstadoReservaConsumoIA.LimiteAlcanzado
                => EstadoGeneracionIA.LimiteAlcanzado,

            _ => EstadoGeneracionIA.ControlConsumoNoDisponible
        };

        var mensaje = estado switch
        {
            EstadoGeneracionIA.SolicitudRepetida
                => "La solicitud ya fue registrada. "
                    + "No se realizará otra generación.",

            EstadoGeneracionIA.ConflictoIdempotencia
                => "La clave de idempotencia "
                    + "ya fue utilizada con otros datos.",

            EstadoGeneracionIA.GeneracionEnCurso
                => "Ya existe una generación en curso "
                    + "para este nutricionista.",

            EstadoGeneracionIA.LimiteAlcanzado
                => "Se alcanzó el límite de generaciones "
                    + "disponibles.",

            _ => "El control de consumo de IA "
                + "no está disponible."
        };

        return new ResultadoGeneracionIADto(
            estado,

            Error: mensaje,

            OperacionId: reserva.OperacionId
        );
    }

    private static ResultadoGeneracionIADto Error(
        EstadoGeneracionIA estado,

        string mensaje
    )
    {
        return new ResultadoGeneracionIADto(
            estado,

            Error: mensaje
        );
    }
}