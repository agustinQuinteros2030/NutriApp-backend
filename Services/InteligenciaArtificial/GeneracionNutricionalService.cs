using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.InteligenciaArtificial;
using NutriApi.DTOs.PlantillasDietas;
using NutriApi.Services.PlantillasDietas;
using NutriApp.Data;
using NutriApp.Enums;

namespace NutriApi.Services.InteligenciaArtificial;

public sealed class GeneracionNutricionalService
    : IGeneracionNutricionalService
{
    private readonly NutriAppDbContext _context;

    private readonly ConstructorContextoNutricional
        _constructorContexto;

    private readonly IProveedorIA _proveedor;

    internal EstadoProveedorIA DisponibilidadLocal => _proveedor.DisponibilidadLocal;

    private readonly ValidadorPlantillaDieta _validador;

    public GeneracionNutricionalService(
        NutriAppDbContext context,

        ConstructorContextoNutricional constructorContexto,

        IProveedorIA proveedor,

        ValidadorPlantillaDieta validador
    )
    {
        _context = context;

        _constructorContexto = constructorContexto;

        _proveedor = proveedor;

        _validador = validador;
    }

    // ==========================================
    // GENERAR DIETA
    // ==========================================

    // ==========================================
    // GENERAR DIETA
    // ==========================================

    public async Task<ResultadoGeneracionIADto> GenerarAsync(
        int nutricionistaId,
        int pacienteId,
        GenerarDietaIADto dto,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        // ======================================
        // VALIDAR SOLICITUD
        // ======================================

        var errorSolicitud = ValidarSolicitud(dto);

        if (errorSolicitud is not null)
        {
            return Error(
                EstadoGeneracionIA.SolicitudInvalida,
                errorSolicitud
            );
        }

        // ======================================
        // VALIDAR PERTENENCIA DEL PACIENTE
        // ======================================

        if (!await PerteneceAsync(
            nutricionistaId,
            pacienteId,
            cancellationToken))
        {
            return Error(
                EstadoGeneracionIA.PacienteNoEncontrado,
                "Paciente no encontrado."
            );
        }

        // ======================================
        // CONSTRUIR CONTEXTO NUTRICIONAL
        // ======================================

        var resultadoContexto =
            await _constructorContexto.ConstruirAsync(
                nutricionistaId,
                dto.AlimentosPermitidosIds,
                dto.AlimentosObligatoriosIds,
                dto.AlimentosExcluidosIds,
                cancellationToken
            );

        if (!resultadoContexto.Exitoso)
        {
            return Error(
                EstadoGeneracionIA.ContextoInvalido,
                resultadoContexto.Error
                    ?? "No se pudo construir el contexto."
            );
        }

        var contexto = resultadoContexto.Contexto!;

        // ======================================
        // CONSTRUIR SOLICITUD DE IA
        // ======================================

        var esquema = EsquemaDietaIA.Crear(
            dto,
            contexto
        );

        var contextoJson =
            EsquemaDietaIA.CrearContexto(
                dto,
                contexto
            );

        var solicitud = new SolicitudProveedorIA(
            EsquemaDietaIA.Instrucciones,
            contextoJson,
            esquema
        );

        cancellationToken.ThrowIfCancellationRequested();

        // ======================================
        // GENERAR PROPUESTA MEDIANTE IA
        // ======================================

        // Las llamadas de producción deben ingresar
        // mediante GeneracionNutricionalProtegidaService,
        // que controla las cuotas y la idempotencia.

        var resultadoProveedor =
            await _proveedor.GenerarAsync(
                solicitud,
                cancellationToken
            );

        cancellationToken.ThrowIfCancellationRequested();

        if (!resultadoProveedor.Exitoso)
        {
            return MapearErrorProveedor(
                resultadoProveedor
            );
        }

        // ======================================
        // VALIDAR Y MAPEAR RESPUESTA
        // ======================================

        var dieta = MapeadorDietaIA.Mapear(
            resultadoProveedor.Contenido ?? string.Empty,
            dto,
            contexto
        );

        if (dieta is null)
        {
            return ErrorRespuesta(
                resultadoProveedor,
                "La propuesta generada no cumple "
                + "las restricciones solicitadas."
            );
        }

        // ======================================
        // REVALIDAR PERTENENCIA DEL PACIENTE
        // ======================================

        if (!await PerteneceAsync(
            nutricionistaId,
            pacienteId,
            cancellationToken))
        {
            return new ResultadoGeneracionIADto(
                EstadoGeneracionIA.PacienteNoEncontrado,

                Error: "Paciente no encontrado.",

                TokensEntrada:
                    resultadoProveedor.TokensEntrada,

                TokensSalida:
                    resultadoProveedor.TokensSalida
            );
        }

        // ======================================
        // VALIDACIONES NUTRICIONALES COMPARTIDAS
        // ======================================

        var errorContenido =
            await _validador.ValidarGuardadoAsync(
                nutricionistaId,

                new GuardarPlantillaDietaDto
                {
                    Nombre = dieta.Nombre,

                    Descripcion = dieta.Descripcion,

                    Contenido = dieta.Contenido
                },

                cancellationToken
            );

        if (errorContenido is not null)
        {
            return ErrorRespuesta(
                resultadoProveedor,

                "La propuesta no supera las "
                + "validaciones nutricionales de THRESH."
            );
        }

        cancellationToken.ThrowIfCancellationRequested();

        // ======================================
        // EVALUAR RESULTADOS NUTRICIONALES
        // FASE 51.7
        // ======================================

        var evaluacion =
            await EvaluadorNutricionalIA.EvaluarAsync(
                _context,
                nutricionistaId,
                dieta,
                contexto,
                cancellationToken
            );

        if (evaluacion is null)
        {
            return ErrorRespuesta(
                resultadoProveedor,

                "No se pudo evaluar la propuesta nutricional. "
                + "Es posible que los alimentos del catálogo "
                + "hayan cambiado durante la generación."
            );
        }

        cancellationToken.ThrowIfCancellationRequested();

        // ======================================
        // CALCULAR HUELLA DEL CATALOGO
        // FASE 51.8.2
        // ======================================

        var huellaCatalogo =
            HuellaConfirmacionIA.CalcularCatalogo(
                dieta,
                contexto
            );

        if (!HuellaConfirmacionIA.EsValida(huellaCatalogo))
        {
            return ErrorRespuesta(
                resultadoProveedor,

                "No se pudo verificar la integridad "
                + "del catálogo nutricional."
            );
        }

        // ======================================
        // REVALIDACION FINAL DEL PACIENTE
        // ======================================

        if (!await PerteneceAsync(
            nutricionistaId,
            pacienteId,
            cancellationToken))
        {
            return new ResultadoGeneracionIADto(
                EstadoGeneracionIA.PacienteNoEncontrado,

                Error: "Paciente no encontrado.",

                TokensEntrada:
                    resultadoProveedor.TokensEntrada,

                TokensSalida:
                    resultadoProveedor.TokensSalida
            );
        }

        cancellationToken.ThrowIfCancellationRequested();

        // ======================================
        // RETORNAR PROPUESTA SIN PERSISTIR
        // ======================================

        return new ResultadoGeneracionIADto(
            EstadoGeneracionIA.Exito,

            Propuesta: new PropuestaDietaIADto(
                pacienteId,
                dieta,
                evaluacion
            )
            {
                HuellaCatalogo = huellaCatalogo
            },

            TokensEntrada:
                resultadoProveedor.TokensEntrada,

            TokensSalida:
                resultadoProveedor.TokensSalida
        );
    }

    // ==========================================
    // VALIDAR SOLICITUD
    // ==========================================

    internal static string? ValidarSolicitud(
    GenerarDietaIADto dto
)
    {
        if (dto is null)
        {
            return "La solicitud no es válida.";
        }

        if (string.IsNullOrWhiteSpace(dto.Nombre)
            || dto.Nombre.Trim().Length > 150)
        {
            return "El nombre de la dieta no es válido.";
        }

        if (dto.Descripcion?.Trim().Length > 500)
        {
            return "La descripción supera el límite permitido.";
        }

        if (dto.FechaInicio == default)
        {
            return "La fecha de inicio es obligatoria.";
        }

        if (dto.FechaFin.HasValue
            && dto.FechaFin.Value < dto.FechaInicio)
        {
            return "La fecha de fin no puede ser anterior "
                + "a la fecha de inicio.";
        }

        if (dto.ObjetivoCalorias <= 0
            || dto.ObjetivoCalorias > 10000m
            || decimal.Round(dto.ObjetivoCalorias, 2)
                != dto.ObjetivoCalorias)
        {
            return "El objetivo calórico no es válido.";
        }

        if (!MacroValido(dto.ObjetivoProteinas)
            || !MacroValido(dto.ObjetivoCarbohidratos)
            || !MacroValido(dto.ObjetivoGrasas))
        {
            return "Los objetivos de macronutrientes "
                + "no son válidos.";
        }

        if (dto.TiposComida is null
            || dto.TiposComida.Length < 1
            || dto.TiposComida.Length > 6)
        {
            return "Debe seleccionar entre una y seis comidas.";
        }

        if (dto.TiposComida.Any(tipo =>
            !Enum.IsDefined(typeof(TipoComida), tipo)))
        {
            return "Uno o más tipos de comida no son válidos.";
        }

        if (dto.TiposComida.Distinct().Count()
            != dto.TiposComida.Length)
        {
            return "Los tipos de comida no pueden repetirse.";
        }

        if (dto.OpcionesPorComida is < 1 or > 3)
        {
            return "Debe solicitar entre uno y tres "
                + "menús por comida.";
        }

        return null;
    }

    // ==========================================
    // VALIDAR MACRONUTRIENTES
    // ==========================================

    private static bool MacroValido(
        decimal? valor
    )
    {
        return !valor.HasValue
            || (
                valor.Value >= 0
                && valor.Value <= 2500m
                && decimal.Round(valor.Value, 2)
                    == valor.Value
            );
    }

    // ==========================================
    // OWNERSHIP
    // ==========================================

    private Task<bool> PerteneceAsync(
        int nutricionistaId,

        int pacienteId,

        CancellationToken cancellationToken
    )
    {
        return _context.Pacientes
            .AsNoTracking()
            .AnyAsync(
                p => p.Id == pacienteId
                    && p.NutricionistaId == nutricionistaId,

                cancellationToken
            );
    }

    // ==========================================
    // MAPEAR ERROR DEL PROVEEDOR
    // ==========================================

    private static ResultadoGeneracionIADto
        MapearErrorProveedor(
            ResultadoProveedorIA resultado
        )
    {
        var estado = resultado.Estado switch
        {
            EstadoProveedorIA.Deshabilitado =>
                EstadoGeneracionIA.Deshabilitada,

            EstadoProveedorIA.SolicitudInvalida =>
                EstadoGeneracionIA.SolicitudInvalida,

            EstadoProveedorIA.LimiteAlcanzado =>
                EstadoGeneracionIA.LimiteAlcanzado,

            EstadoProveedorIA.RespuestaInvalida =>
                EstadoGeneracionIA.RespuestaInvalida,

            EstadoProveedorIA.Timeout =>
                EstadoGeneracionIA.Timeout,

            _ =>
                EstadoGeneracionIA.ProveedorNoDisponible
        };

        var mensaje = estado switch
        {
            EstadoGeneracionIA.Deshabilitada =>
                "La inteligencia artificial está deshabilitada.",

            EstadoGeneracionIA.SolicitudInvalida =>
                "La solicitud de generación no es válida.",

            EstadoGeneracionIA.LimiteAlcanzado =>
                "Se alcanzó el límite de generación disponible.",

            EstadoGeneracionIA.RespuestaInvalida =>
                "El proveedor devolvió una respuesta inválida.",

            EstadoGeneracionIA.Timeout =>
                "El proveedor superó el tiempo de espera.",

            _ =>
                "El proveedor de inteligencia artificial "
                + "no está disponible."
        };

        return new ResultadoGeneracionIADto(
            estado,

            Error: mensaje,

            TokensEntrada: resultado.TokensEntrada,

            TokensSalida: resultado.TokensSalida
        );
    }

    // ==========================================
    // ERRORES
    // ==========================================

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

    private static ResultadoGeneracionIADto ErrorRespuesta(
        ResultadoProveedorIA proveedor,

        string mensaje
    )
    {
        return new ResultadoGeneracionIADto(
            EstadoGeneracionIA.RespuestaInvalida,

            Error: mensaje,

            TokensEntrada: proveedor.TokensEntrada,

            TokensSalida: proveedor.TokensSalida
        );
    }
}