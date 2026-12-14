using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.Dietas;
using NutriApi.DTOs.PlantillasDietas;
using NutriApi.Services.InteligenciaArtificial;
using NutriApi.Services.PlantillasDietas;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Dietas;
using NutriApp.Models.InteligenciaArtificial;

namespace NutriApi.Services.Dietas;

public sealed class CreadorDietaDesdeContenido
{
    private readonly NutriAppDbContext _context;

    private readonly IDietaService _dietaService;

    private readonly ValidadorPlantillaDieta _validador;

    public CreadorDietaDesdeContenido(
        NutriAppDbContext context,
        IDietaService dietaService,
        ValidadorPlantillaDieta validador
    )
    {
        _context = context;

        _dietaService = dietaService;

        _validador = validador;
    }

    // ==========================================
    // CREAR DIETA DESDE CONTENIDO NUEVO
    // ==========================================

    public async Task<ResultadoDieta<DietaDetalleDto>> CrearAsync(
        int nutricionistaId,
        int pacienteId,
        CrearDietaDesdeContenidoDto dto,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!await PerteneceAsync(
            nutricionistaId,
            pacienteId,
            cancellationToken))
        {
            return NoEncontrado();
        }

        if (dto is null)
        {
            return Error("La solicitud no es válida.");
        }

        if (dto.FechaInicio == default)
        {
            return Error(
                "La fecha de inicio es obligatoria."
            );
        }

        if (dto.FechaFin.HasValue
            && dto.FechaFin.Value < dto.FechaInicio)
        {
            return Error(
                "La fecha de fin no puede ser anterior "
                + "a la fecha de inicio."
            );
        }

        var contenido = dto.Contenido;

        var error = await ValidarNuevoAsync(
            nutricionistaId,
            dto,
            cancellationToken
        );

        if (error is not null)
        {
            return Error(error);
        }

        return await PersistirAsync(
            nutricionistaId,
            pacienteId,
            dto.Nombre.Trim(),
            Limpiar(dto.Descripcion),
            dto.FechaInicio,
            dto.FechaFin,
            contenido!,
            validarNuevo: true,
            cancellationToken: cancellationToken
        );
    }

    // ==========================================
    // CONFIRMAR DIETA GENERADA POR IA
    // ==========================================

    public async Task<ResultadoDieta<DietaDetalleDto>>
        ConfirmarGeneracionAsync(
            int nutricionistaId,

            int pacienteId,

            Guid operacionId,

            CrearDietaDesdeContenidoDto dto,

            CancellationToken cancellationToken = default
        )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!await PerteneceAsync(
            nutricionistaId,

            pacienteId,

            cancellationToken))
        {
            return NoEncontrado();
        }

        if (operacionId == Guid.Empty)
        {
            return Error(
                "La operación de generación no es válida."
            );
        }

        if (dto is null || dto.Contenido is null)
        {
            return Error(
                "La propuesta nutricional no es válida."
            );
        }

        if (string.IsNullOrWhiteSpace(dto.Nombre)
            || dto.Nombre.Trim().Length > 150)
        {
            return Error(
                "El nombre de la dieta no es válido."
            );
        }

        if (dto.FechaInicio == default)
        {
            return Error(
                "La fecha de inicio es obligatoria."
            );
        }

        if (dto.FechaFin.HasValue
            && dto.FechaFin.Value < dto.FechaInicio)
        {
            return Error(
                "La fecha de fin no puede ser anterior "
                + "a la fecha de inicio."
            );
        }

        var hashPropuesta =
            HuellaConfirmacionIA.CalcularPropuesta(
                dto
            );

        return await PersistirAsync(
            nutricionistaId,

            pacienteId,

            dto.Nombre.Trim(),

            Limpiar(dto.Descripcion),

            dto.FechaInicio,

            dto.FechaFin,

            dto.Contenido,

            validarNuevo: true,

            cancellationToken: cancellationToken,

            operacionId: operacionId,

            hashPropuesta: hashPropuesta
        );
    }

    // ==========================================
    // CREAR DIETA DESDE PLANTILLA EXISTENTE
    // ==========================================

    internal async Task<ResultadoDieta<DietaDetalleDto>>
        CrearDesdePlantillaAsync(
            int nutricionistaId,
            int pacienteId,
            string nombre,
            string? descripcion,
            PlantillaDietaContenidoDto contenido,
            CancellationToken cancellationToken = default
        )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!await PerteneceAsync(
            nutricionistaId,
            pacienteId,
            cancellationToken))
        {
            return NoEncontrado();
        }

        if (contenido is null
            || !ValidadorPlantillaDieta.EstructuraValida(contenido))
        {
            return Error(
                "El contenido de la plantilla no es válido."
            );
        }

        var error = await ValidarPlantillaAsync(
            nutricionistaId,
            contenido,
            cancellationToken
        );

        if (error is not null)
        {
            return Error(error);
        }

        return await PersistirAsync(
            nutricionistaId,
            pacienteId,
            nombre,
            descripcion,
            DateOnly.FromDateTime(DateTime.UtcNow),
            null,
            contenido,
            validarNuevo: false,
            cancellationToken: cancellationToken
        );
    }

    // ==========================================
    // VALIDAR CONTENIDO NUEVO
    // ==========================================

    private async Task<string?> ValidarNuevoAsync(
        int nutricionistaId,
        CrearDietaDesdeContenidoDto dto,
        CancellationToken cancellationToken
    )
    {
        var error = await _validador.ValidarGuardadoAsync(
            nutricionistaId,

            new GuardarPlantillaDietaDto
            {
                Nombre = dto.Nombre,

                Descripcion = dto.Descripcion,

                Contenido = dto.Contenido
            },

            cancellationToken
        );

        if (error is not null)
        {
            return error;
        }

        var contieneAlimentos = dto.Contenido!
            .Comidas
            .SelectMany(c => c.Secciones)
            .SelectMany(s => s.Opciones)
            .SelectMany(o => o.Items)
            .Any();

        if (!contieneAlimentos)
        {
            return "La dieta debe contener al menos un alimento.";
        }

        return null;
    }

    // ==========================================
    // VALIDAR PLANTILLA EXISTENTE
    // ==========================================

    private async Task<string?> ValidarPlantillaAsync(
        int nutricionistaId,
        PlantillaDietaContenidoDto contenido,
        CancellationToken cancellationToken
    )
    {
        var error = await _validador.ValidarContenidoAsync(
            nutricionistaId,
            contenido,
            cancellationToken
        );

        return error
            ?? ValidadorPlantillaDieta.ValidarCamposContenido(
                contenido
            );
    }

    // ==========================================
    // PERSISTENCIA TRANSACCIONAL
    // ==========================================

    // ==========================================
    // PERSISTENCIA TRANSACCIONAL
    // ==========================================

    private async Task<ResultadoDieta<DietaDetalleDto>>
        PersistirAsync(
            int nutricionistaId,

            int pacienteId,

            string nombre,

            string? descripcion,

            DateOnly fechaInicio,

            DateOnly? fechaFin,

            PlantillaDietaContenidoDto contenido,

            bool validarNuevo,

            CancellationToken cancellationToken,

            Guid? operacionId = null,

            string? hashPropuesta = null
        )
    {
        var estrategia =
            _context.Database.CreateExecutionStrategy();

        ResultadoDieta<int> resultado;

        try
        {
            resultado = await estrategia.ExecuteAsync(
                async token =>
                {
                    _context.ChangeTracker.Clear();

                    await using var transaccion =
                        await _context.Database
                            .BeginTransactionAsync(token);

                    // ==================================
                    // BLOQUEAR PACIENTE
                    // ==================================

                    await ConcurrenciaDietaPaciente
                        .BloquearPacienteAsync(
                            _context,

                            pacienteId,

                            token
                        );

                    // ==================================
                    // REVALIDAR PERTENENCIA
                    // ==================================

                    if (!await PerteneceAsync(
                        nutricionistaId,

                        pacienteId,

                        token))
                    {
                        return new ResultadoDieta<int>
                        {
                            Exitoso = false,

                            Error = "Paciente no encontrado.",

                            TipoError =
                                TipoErrorDieta.NoEncontrado
                        };
                    }

                    // ==================================
                    // IDEMPOTENCIA DE CONFIRMACION IA
                    // ==================================

                    OperacionGeneracionIA? operacion = null;

                    if (operacionId.HasValue)
                    {
                        operacion =
                            await _context.OperacionesGeneracionIA
                                .SingleOrDefaultAsync(
                                    x =>
                                        x.Id == operacionId.Value

                                        && x.NutricionistaId
                                            == nutricionistaId

                                        && x.PacienteId
                                            == pacienteId,

                                    token
                                );

                        var decision =
                            PoliticaConfirmacionIA.Evaluar(
                                operacion,

                                nutricionistaId,

                                pacienteId,

                                hashPropuesta ?? string.Empty
                            );

                        if (decision.Estado
                            == EstadoConfirmacionIA.NoEncontrada)
                        {
                            return new ResultadoDieta<int>
                            {
                                Exitoso = false,

                                Error =
                                    "La generación no fue encontrada.",

                                TipoError =
                                    TipoErrorDieta.NoEncontrado
                            };
                        }

                        if (decision.Estado
                            == EstadoConfirmacionIA.Conflicto)
                        {
                            return new ResultadoDieta<int>
                            {
                                Exitoso = false,

                                Error =
                                    "La propuesta fue modificada "
                                    + "o no está disponible "
                                    + "para confirmación.",

                                TipoError =
                                    TipoErrorDieta.Conflicto
                            };
                        }

                        if (decision.Estado
                            == EstadoConfirmacionIA.Repetida)
                        {
                            // No generamos otra versión.
                            // Devolvemos la dieta existente.

                            return new ResultadoDieta<int>
                            {
                                Exitoso = true,

                                Datos = decision.DietaId!.Value,

                                TipoError =
                                    TipoErrorDieta.Ninguno
                            };
                        }
                    }

                    // ==================================
                    // REVALIDAR CONTENIDO NUTRICIONAL
                    // ==================================

                    var dto = new CrearDietaDesdeContenidoDto
                    {
                        Nombre = nombre,

                        Descripcion = descripcion,

                        FechaInicio = fechaInicio,

                        FechaFin = fechaFin,

                        Contenido = contenido
                    };

                    var error = validarNuevo

                        ? await ValidarNuevoAsync(
                            nutricionistaId,

                            dto,

                            token
                        )

                        : await ValidarPlantillaAsync(
                            nutricionistaId,

                            contenido,

                            token
                        );

                    if (error is not null)
                    {
                        return new ResultadoDieta<int>
                        {
                            Exitoso = false,

                            Error = error,

                            TipoError =
                                TipoErrorDieta.Validacion
                        };
                    }

                    // ==================================
                    // REVALIDAR CATALOGO DE IA
                    // ==================================

                    if (operacion is not null)
                    {
                        var alimentosIds =
                            HuellaConfirmacionIA
                                .ObtenerAlimentosIds(dto);

                        // ==================================
                        // BLOQUEAR ALIMENTOS Y CATEGORIAS
                        // ==================================

                        // Los bloqueos permanecen activos
                        // hasta finalizar la transacción.

                        await _context.Database
                            .ExecuteSqlInterpolatedAsync(
                                $"""
            SELECT a."Id"
            FROM "Alimentos" AS a
            INNER JOIN "CategoriasAlimentos" AS c
                ON c."Id" = a."CategoriaAlimentoId"
            WHERE a."NutricionistaId" = {nutricionistaId}
                AND c."NutricionistaId" = {nutricionistaId}
                AND a."Id" = ANY({alimentosIds})
            ORDER BY a."Id"
            FOR SHARE OF a, c
            """,

                                token
                            );

                        // ==================================
                        // RECONSULTAR CATALOGO
                        // ==================================

                        var constructor =
                            new ConstructorContextoNutricional(
                                _context
                            );

                        var contextoActual =
                            await constructor.ConstruirAsync(
                                nutricionistaId,

                                alimentosPermitidosIds:
                                    alimentosIds,

                                cancellationToken:
                                    token
                            );

                        if (!contextoActual.Exitoso)
                        {
                            return new ResultadoDieta<int>
                            {
                                Exitoso = false,

                                Error =
                                    "Los alimentos de la propuesta "
                                    + "ya no están disponibles.",

                                TipoError =
                                    TipoErrorDieta.Conflicto
                            };
                        }

                        // ==================================
                        // COMPROBAR HUELLA DE INTEGRIDAD
                        // ==================================

                        var hashActual =
                            HuellaConfirmacionIA.CalcularCatalogo(
                                dto,

                                contextoActual.Contexto!
                            );

                        if (hashActual is null

                            || !string.Equals(
                                operacion.HashCatalogo,

                                hashActual,

                                StringComparison.Ordinal))
                        {
                            return new ResultadoDieta<int>
                            {
                                Exitoso = false,

                                Error =
                                    "El catálogo nutricional cambió "
                                    + "desde la generación. "
                                    + "Generá una nueva propuesta.",

                                TipoError =
                                    TipoErrorDieta.Conflicto
                            };
                        }
                    }

                    // ==================================
                    // OBTENER SIGUIENTE VERSION
                    // ==================================

                    var version =
                        await ConcurrenciaDietaPaciente
                            .ObtenerSiguienteVersionAsync(
                                _context,

                                pacienteId,

                                token
                            );

                    // ==================================
                    // CREAR DIETA
                    // ==================================

                    var dieta = new Dieta
                    {
                        PacienteId = pacienteId,

                        Nombre = nombre,

                        Descripcion = descripcion,

                        Version = version,

                        FechaInicio = fechaInicio,

                        FechaFin = fechaFin,

                        Estado = EstadoDieta.Borrador,

                        ObservacionesGenerales =
                            contenido.ObservacionesGenerales,

                        ObjetivoCalorias =
                            contenido.ObjetivoCalorias,

                        ObjetivoProteinas =
                            contenido.ObjetivoProteinas,

                        ObjetivoCarbohidratos =
                            contenido.ObjetivoCarbohidratos,

                        ObjetivoGrasas =
                            contenido.ObjetivoGrasas,

                        FechaCreacion = DateTime.UtcNow
                    };

                    AgregarArbol(
                        dieta,

                        contenido
                    );

                    await _context.SaveChangesAsync(token);

                    // ==================================
                    // REGISTRAR CONFIRMACION
                    // ==================================

                    if (operacion is not null)
                    {
                        operacion.DietaConfirmadaId =
                            dieta.Id;

                        await _context.SaveChangesAsync(token);
                    }

                    // ==================================
                    // COMMIT ATOMICO
                    // ==================================

                    await transaccion.CommitAsync(token);

                    return new ResultadoDieta<int>
                    {
                        Exitoso = true,

                        Datos = dieta.Id,

                        TipoError = TipoErrorDieta.Ninguno
                    };
                },

                cancellationToken
            );
        }
        catch (DbUpdateException ex)
            when (ConcurrenciaDietaPaciente.EsVersionDuplicada(ex))
        {
            _context.ChangeTracker.Clear();

            return Error(
                "Otra operación asignó esa versión de dieta. "
                + "Intentá nuevamente."
            );
        }

        if (!resultado.Exitoso)
        {
            return new ResultadoDieta<DietaDetalleDto>
            {
                Exitoso = false,

                Error = resultado.Error,

                TipoError = resultado.TipoError
            };
        }

        return await _dietaService.ObtenerPorIdAsync(
            nutricionistaId,

            pacienteId,

            resultado.Datos
        );
    }

    // ==========================================
    // CONSTRUIR ÁRBOL DE LA DIETA
    // ==========================================

    private void AgregarArbol(
        Dieta dieta,
        PlantillaDietaContenidoDto contenido
    )
    {
        _context.Dietas.Add(dieta);

        AgregarHidratacion(dieta, contenido);

        AgregarSuplementacion(dieta, contenido);

        AgregarComidas(dieta, contenido);
    }

    // ==========================================
    // HIDRATACIÓN
    // ==========================================

    private void AgregarHidratacion(
        Dieta dieta,
        PlantillaDietaContenidoDto contenido
    )
    {
        if (contenido.Hidratacion is not { } hidratacion)
        {
            return;
        }

        _context.HidratacionesDietas.Add(
            new HidratacionDieta
            {
                Dieta = dieta,

                MililitrosDiarios =
                    hidratacion.MililitrosDiarios,

                VasosDiarios =
                    hidratacion.VasosDiarios,

                Observaciones =
                    hidratacion.Observaciones
            }
        );
    }

    // ==========================================
    // SUPLEMENTACIÓN
    // ==========================================

    private void AgregarSuplementacion(
        Dieta dieta,
        PlantillaDietaContenidoDto contenido
    )
    {
        if (contenido.Suplementacion is not { } suplementoDto)
        {
            return;
        }

        var suplementacion = new SuplementacionDieta
        {
            Dieta = dieta,

            ObservacionesGenerales =
                suplementoDto.ObservacionesGenerales
        };

        _context.SuplementacionesDietas.Add(
            suplementacion
        );

        foreach (var item in suplementoDto.Items
            .OrderBy(i => i.Orden))
        {
            _context.ItemsSuplementacion.Add(
                new ItemSuplementacion
                {
                    SuplementacionDieta = suplementacion,

                    Nombre = item.Nombre,

                    Cantidad = item.Cantidad,

                    Unidad = item.Unidad,

                    Momento = item.Momento,

                    Indicaciones = item.Indicaciones,

                    Orden = item.Orden
                }
            );
        }
    }

    // ==========================================
    // COMIDAS
    // ==========================================

    private void AgregarComidas(
        Dieta dieta,
        PlantillaDietaContenidoDto contenido
    )
    {
        foreach (var comidaDto in contenido.Comidas
            .OrderBy(c => c.Orden))
        {
            var comida = new Comida
            {
                Dieta = dieta,

                Nombre = comidaDto.Nombre,

                Tipo = (TipoComida)comidaDto.Tipo,

                Orden = comidaDto.Orden,

                Observaciones = comidaDto.Observaciones,

                ObjetivoCalorias =
                    comidaDto.ObjetivoCalorias,

                ObjetivoProteinas =
                    comidaDto.ObjetivoProteinas,

                ObjetivoCarbohidratos =
                    comidaDto.ObjetivoCarbohidratos,

                ObjetivoGrasas =
                    comidaDto.ObjetivoGrasas
            };

            _context.Comidas.Add(comida);

            AgregarSecciones(
                comida,
                comidaDto.Secciones
            );
        }
    }

    // ==========================================
    // SECCIONES
    // ==========================================

    private void AgregarSecciones(
        Comida comida,
        IEnumerable<PlantillaSeccionDto> secciones
    )
    {
        foreach (var seccionDto in secciones
            .OrderBy(s => s.Orden))
        {
            var seccion = new SeccionComida
            {
                Comida = comida,

                Nombre = seccionDto.Nombre,

                Tipo = (TipoSeccionComida)seccionDto.Tipo,

                Orden = seccionDto.Orden,

                Observaciones = seccionDto.Observaciones
            };

            _context.SeccionesComidas.Add(seccion);

            AgregarOpciones(
                seccion,
                seccionDto.Opciones
            );
        }
    }

    // ==========================================
    // OPCIONES
    // ==========================================

    private void AgregarOpciones(
        SeccionComida seccion,
        IEnumerable<PlantillaOpcionDto> opciones
    )
    {
        foreach (var opcionDto in opciones
            .OrderBy(o => o.Orden))
        {
            var opcion = new OpcionSeccionComida
            {
                SeccionComida = seccion,

                Nombre = opcionDto.Nombre,

                Orden = opcionDto.Orden,

                EsPredeterminada =
                    opcionDto.EsPredeterminada,

                Observaciones =
                    opcionDto.Observaciones
            };

            _context.OpcionesSeccionesComidas.Add(opcion);

            AgregarItems(
                opcion,
                opcionDto.Items
            );
        }
    }

    // ==========================================
    // ÍTEMS ALIMENTICIOS
    // ==========================================

    private void AgregarItems(
        OpcionSeccionComida opcion,
        IEnumerable<PlantillaItemDto> items
    )
    {
        foreach (var itemDto in items
            .OrderBy(i => i.Orden))
        {
            var item = new ItemOpcionComida
            {
                OpcionSeccionComida = opcion,

                AlimentoId = itemDto.AlimentoId,

                Cantidad = itemDto.Cantidad,

                UnidadMedida =
                    (UnidadMedida)itemDto.UnidadMedida,

                Indicaciones = itemDto.Indicaciones,

                Orden = itemDto.Orden
            };

            _context.ItemsOpcionesComidas.Add(item);

            AgregarAlternativas(
                item,
                itemDto.Alternativas
            );
        }
    }

    // ==========================================
    // ALTERNATIVAS
    // ==========================================

    private void AgregarAlternativas(
        ItemOpcionComida item,
        IEnumerable<PlantillaAlternativaDto> alternativas
    )
    {
        foreach (var alternativaDto in alternativas)
        {
            _context.AlternativasItemsComidas.Add(
                new AlternativaItemComida
                {
                    ItemOpcionComida = item,

                    AlimentoId =
                        alternativaDto.AlimentoId,

                    GrupoEquivalenciaId =
                        alternativaDto.GrupoEquivalenciaId,

                    Activa =
                        alternativaDto.Activa
                }
            );
        }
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
                p =>
                    p.Id == pacienteId
                    && p.NutricionistaId == nutricionistaId,

                cancellationToken
            );
    }

    // ==========================================
    // UTILIDADES
    // ==========================================

    private static string? Limpiar(string? valor)
    {
        return string.IsNullOrWhiteSpace(valor)
            ? null
            : valor.Trim();
    }

    private static ResultadoDieta<DietaDetalleDto> Error(
        string mensaje
    )
    {
        return new ResultadoDieta<DietaDetalleDto>
        {
            Exitoso = false,

            Error = mensaje,

            TipoError = TipoErrorDieta.Validacion
        };
    }

    private static ResultadoDieta<DietaDetalleDto>
        NoEncontrado()
    {
        return new ResultadoDieta<DietaDetalleDto>
        {
            Exitoso = false,

            Error = "Paciente no encontrado.",

            TipoError = TipoErrorDieta.NoEncontrado
        };
    }
}