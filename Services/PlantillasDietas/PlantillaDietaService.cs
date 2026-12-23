using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NutriApi.Calculos;
using NutriApi.DTOs.Dietas;
using NutriApi.DTOs.PlantillasDietas;
using NutriApi.Services.Dietas;
using NutriApi.Utilidades;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Dietas;
using NutriApp.Models.PlantillasDietas;

namespace NutriApi.Services.PlantillasDietas;

public class PlantillaDietaService : IPlantillaDietaService
{
    private readonly NutriAppDbContext _context;

    private readonly IDietaService _dietaService;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public PlantillaDietaService(NutriAppDbContext context, IDietaService dietaService)
    {
        _context = context;

        _dietaService = dietaService;
    }

    public async Task<ResultadoDieta<PlantillaDietaDetalleDto>> CrearAsync(
    int nutricionistaId,
    GuardarPlantillaDietaDto dto
)
    {
        var error = await ValidarGuardadoAsync(
            nutricionistaId,
            dto
        );

        if (error is not null)
        {
            return Error<PlantillaDietaDetalleDto>(
                error,
                TipoErrorDieta.Validacion
            );
        }

        var contenido = dto.Contenido!;

        var plantilla = new PlantillaDieta
        {
            NutricionistaId = nutricionistaId,

            Nombre = dto.Nombre.Trim(),

            Descripcion = Limpiar(dto.Descripcion),

            ContenidoJson = JsonSerializer.Serialize(
                contenido,
                JsonOptions
            ),

            FechaCreacion = DateTime.UtcNow,

            FechaActualizacion = null,
        };

        _context.PlantillasDietas.Add(plantilla);

        await _context.SaveChangesAsync();

        return new ResultadoDieta<PlantillaDietaDetalleDto>
        {
            Exitoso = true,

            Datos = MapearDetalle(plantilla, contenido),

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    public async Task<ResultadoDieta<PlantillaDietaDetalleDto>> ActualizarAsync(
    int nutricionistaId,
    int plantillaId,
    GuardarPlantillaDietaDto dto
)
    {
        var plantilla = await _context.PlantillasDietas
            .FirstOrDefaultAsync(p =>
                p.Id == plantillaId
                && p.NutricionistaId == nutricionistaId
            );

        if (plantilla is null)
        {
            return Error<PlantillaDietaDetalleDto>(
                "Plantilla no encontrada.",
                TipoErrorDieta.NoEncontrado
            );
        }

        var error = await ValidarGuardadoAsync(
            nutricionistaId,
            dto
        );

        if (error is not null)
        {
            return Error<PlantillaDietaDetalleDto>(
                error,
                TipoErrorDieta.Validacion
            );
        }

        var contenido = dto.Contenido!;

        plantilla.Nombre = dto.Nombre.Trim();

        plantilla.Descripcion = Limpiar(dto.Descripcion);

        plantilla.ContenidoJson = JsonSerializer.Serialize(
            contenido,
            JsonOptions
        );

        plantilla.FechaActualizacion = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        return new ResultadoDieta<PlantillaDietaDetalleDto>
        {
            Exitoso = true,

            Datos = MapearDetalle(plantilla, contenido),

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    public async Task<ResultadoDieta<PlantillaDietaDetalleDto>> DuplicarAsync(
    int nutricionistaId,
    int plantillaId
)
    {
        var plantilla = await _context.PlantillasDietas
            .AsNoTracking()
            .FirstOrDefaultAsync(p =>
                p.Id == plantillaId
                && p.NutricionistaId == nutricionistaId
            );

        if (plantilla is null)
        {
            return Error<PlantillaDietaDetalleDto>(
                "Plantilla no encontrada.",
                TipoErrorDieta.NoEncontrado
            );
        }

        var contenido = Deserializar(
            plantilla.ContenidoJson
        );

        if (contenido is null)
        {
            return Error<PlantillaDietaDetalleDto>(
                "El contenido de la plantilla no es válido.",
                TipoErrorDieta.Validacion
            );
        }

        const string sufijo = " (copia)";

        var nombreOriginal = plantilla.Nombre.Trim();

        var longitudMaxima = 150 - sufijo.Length;

        if (nombreOriginal.Length > longitudMaxima)
        {
            nombreOriginal = nombreOriginal[..longitudMaxima];

            if (char.IsHighSurrogate(nombreOriginal[^1]))
            {
                nombreOriginal = nombreOriginal[..^1];
            }

            nombreOriginal = nombreOriginal.TrimEnd();
        }

        var dto = new GuardarPlantillaDietaDto
        {
            Nombre = nombreOriginal + sufijo,

            Descripcion = plantilla.Descripcion,

            Contenido = contenido,
        };

        return await CrearAsync(
            nutricionistaId,
            dto
        );
    }

    // ==========================================
    // CREAR DESDE DIETA
    // ==========================================

    public async Task<ResultadoDieta<PlantillaDietaDetalleDto>> CrearDesdeDietaAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        CrearPlantillaDietaDto dto
    )
    {
        if (string.IsNullOrWhiteSpace(dto.Nombre))
        {
            return Error<PlantillaDietaDetalleDto>(
                "El nombre de la plantilla es obligatorio.",
                TipoErrorDieta.Validacion
            );
        }

        if (dto.Nombre.Trim().Length > 150)
        {
            return Error<PlantillaDietaDetalleDto>(
                "El nombre no puede superar los 150 caracteres.",
                TipoErrorDieta.Validacion
            );
        }

        if (dto.Descripcion?.Trim().Length > 500)
        {
            return Error<PlantillaDietaDetalleDto>(
                "La descripción no puede superar los 500 caracteres.",
                TipoErrorDieta.Validacion
            );
        }

        /*
         * Cargamos todo el árbol reutilizable.
         *
         * El ownership exige:
         *
         * dieta
         * -> paciente
         * -> nutricionista autenticado
         */

        var dieta = await ConcurrenciaDietaPaciente.LeerInstantaneaAsync(
     _context,
     () => _context
         .Dietas.AsNoTracking()
         .Include(d => d.Comidas)
             .ThenInclude(c => c.Secciones)
                 .ThenInclude(s => s.Opciones)
                     .ThenInclude(o => o.Items)
                         .ThenInclude(i => i.Alternativas)
         .Include(d => d.Hidratacion)
         .Include(d => d.Suplementacion)
             .ThenInclude(s => s!.Items)
         .AsSplitQuery()
         .FirstOrDefaultAsync(d =>
             d.Id == dietaId
             && d.PacienteId == pacienteId
             && d.Paciente.NutricionistaId == nutricionistaId
         )
 );

        if (dieta is null)
        {
            return Error<PlantillaDietaDetalleDto>(
                "Dieta no encontrada.",
                TipoErrorDieta.NoEncontrado
            );
        }

        var contenido = MapearContenido(dieta);

        var json = JsonSerializer.Serialize(contenido, JsonOptions);

        var plantilla = new PlantillaDieta
        {
            NutricionistaId = nutricionistaId,

            Nombre = dto.Nombre.Trim(),

            Descripcion = Limpiar(dto.Descripcion),

            ContenidoJson = json,

            FechaCreacion = DateTime.UtcNow,
        };

        _context.PlantillasDietas.Add(plantilla);

        await _context.SaveChangesAsync();

        return new ResultadoDieta<PlantillaDietaDetalleDto>
        {
            Exitoso = true,

            Datos = MapearDetalle(plantilla, contenido),

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    // ==========================================
    // LISTAR
    // ==========================================

    public async Task<ResultadoDieta<List<PlantillaDietaListadoDto>>> ObtenerTodasAsync(
        int nutricionistaId
    )
    {
        var resultado = _context.Database.IsNpgsql()
            ? await ConsultarListado(nutricionistaId).ToListAsync()
            : await _context.PlantillasDietas.AsNoTracking()
                .Where(p => p.NutricionistaId == nutricionistaId)
                .OrderByDescending(p => p.FechaCreacion)
                .Select(p => MapearListado(p))
                .ToListAsync();

        return new ResultadoDieta<List<PlantillaDietaListadoDto>>
        {
            Exitoso = true,

            Datos = resultado,

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    // ==========================================
    // DETALLE
    // ==========================================

    public async Task<ResultadoDieta<PlantillaDietaDetalleDto>> ObtenerPorIdAsync(
        int nutricionistaId,
        int plantillaId
    )
    {
        var plantilla = await _context
            .PlantillasDietas.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == plantillaId && p.NutricionistaId == nutricionistaId);

        if (plantilla is null)
        {
            return Error<PlantillaDietaDetalleDto>(
                "Plantilla no encontrada.",
                TipoErrorDieta.NoEncontrado
            );
        }

        var contenido = Deserializar(plantilla.ContenidoJson);

        if (contenido is null)
        {
            return Error<PlantillaDietaDetalleDto>(
                "El contenido de la plantilla no es válido.",
                TipoErrorDieta.Validacion
            );
        }

        return new ResultadoDieta<PlantillaDietaDetalleDto>
        {
            Exitoso = true,

            Datos = MapearDetalle(plantilla, contenido),

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    // ==========================================
    // APLICAR A PACIENTE
    // ==========================================

    public async Task<ResultadoDieta<DietaDetalleDto>> AplicarAPacienteAsync(
        int nutricionistaId,
        int plantillaId,
        int pacienteId
    )
    {
        var plantilla = await _context
            .PlantillasDietas.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == plantillaId && p.NutricionistaId == nutricionistaId);

        if (plantilla is null)
        {
            return Error<DietaDetalleDto>("Plantilla no encontrada.", TipoErrorDieta.NoEncontrado);
        }

        var pacienteExiste = await _context
            .Pacientes.AsNoTracking()
            .AnyAsync(p => p.Id == pacienteId && p.NutricionistaId == nutricionistaId);

        if (!pacienteExiste)
        {
            return Error<DietaDetalleDto>("Paciente no encontrado.", TipoErrorDieta.NoEncontrado);
        }

        var contenido = Deserializar(plantilla.ContenidoJson);

        if (contenido is null)
        {
            return Error<DietaDetalleDto>(
                "El contenido de la plantilla no es válido.",
                TipoErrorDieta.Validacion
            );
        }

        var estrategia = _context.Database.CreateExecutionStrategy();
        (int DietaId, string? Error) persistencia;

        try
        {
            persistencia = await estrategia.ExecuteAsync(async () =>
            {
                _context.ChangeTracker.Clear();

                await using var transaccion = await ConcurrenciaDietaPaciente.IniciarTransaccionPacienteAsync(
                    _context, pacienteId
                );
                var error = await ValidarContenidoAsync(nutricionistaId, contenido, bloquearAlimentos: true)
                    ?? ValidarCamposContenido(contenido);
                if (error is not null)
                {
                    return (0, error);
                }

                var siguienteVersion = await ConcurrenciaDietaPaciente.ObtenerSiguienteVersionConPacienteBloqueadoAsync(
                    _context, pacienteId, CancellationToken.None
                );

                var nuevaDieta = new Dieta
                {
                    PacienteId = pacienteId,
                    Nombre = plantilla.Nombre,
                    Descripcion = plantilla.Descripcion,
                    Version = siguienteVersion,
                    FechaInicio = DateOnly.FromDateTime(DateTime.UtcNow),
                    FechaFin = null,
                    Estado = EstadoDieta.Borrador,
                    ObservacionesGenerales = contenido.ObservacionesGenerales,
                    ObjetivoCalorias = contenido.ObjetivoCalorias,
                    ObjetivoProteinas = contenido.ObjetivoProteinas,
                    ObjetivoCarbohidratos = contenido.ObjetivoCarbohidratos,
                    ObjetivoGrasas = contenido.ObjetivoGrasas,
                    FechaCreacion = DateTime.UtcNow,
                };

                _context.Dietas.Add(nuevaDieta);

                if (contenido.Hidratacion is not null)
                {
                    _context.HidratacionesDietas.Add(
                        new HidratacionDieta
                        {
                            Dieta = nuevaDieta,
                            MililitrosDiarios = contenido.Hidratacion.MililitrosDiarios,
                            VasosDiarios = contenido.Hidratacion.VasosDiarios,
                            Observaciones = contenido.Hidratacion.Observaciones,
                        }
                    );
                }

                if (contenido.Suplementacion is not null)
                {
                    var suplementacion = new SuplementacionDieta
                    {
                        Dieta = nuevaDieta,
                        ObservacionesGenerales = contenido.Suplementacion.ObservacionesGenerales,
                    };

                    _context.SuplementacionesDietas.Add(suplementacion);

                    foreach (var itemDto in contenido.Suplementacion.Items.OrderBy(i => i.Orden))
                    {
                        _context.ItemsSuplementacion.Add(
                            new ItemSuplementacion
                            {
                                SuplementacionDieta = suplementacion,
                                Nombre = itemDto.Nombre,
                                Cantidad = itemDto.Cantidad,
                                Unidad = itemDto.Unidad,
                                Momento = itemDto.Momento,
                                Indicaciones = itemDto.Indicaciones,
                                Orden = itemDto.Orden,
                            }
                        );
                    }
                }

                foreach (var comidaDto in contenido.Comidas.OrderBy(c => c.Orden))
                {
                    var comida = new Comida
                    {
                        Dieta = nuevaDieta,
                        Nombre = comidaDto.Nombre,
                        Tipo = (TipoComida)comidaDto.Tipo,
                        Orden = comidaDto.Orden,
                        Observaciones = comidaDto.Observaciones,
                        ObjetivoCalorias = comidaDto.ObjetivoCalorias,
                        ObjetivoProteinas = comidaDto.ObjetivoProteinas,
                        ObjetivoCarbohidratos = comidaDto.ObjetivoCarbohidratos,
                        ObjetivoGrasas = comidaDto.ObjetivoGrasas,
                    };

                    _context.Comidas.Add(comida);

                    foreach (var seccionDto in comidaDto.Secciones.OrderBy(s => s.Orden))
                    {
                        var seccion = new SeccionComida
                        {
                            Comida = comida,
                            Nombre = seccionDto.Nombre,
                            Tipo = (TipoSeccionComida)seccionDto.Tipo,
                            Orden = seccionDto.Orden,
                            Observaciones = seccionDto.Observaciones,
                        };

                        _context.SeccionesComidas.Add(seccion);

                        foreach (var opcionDto in seccionDto.Opciones.OrderBy(o => o.Orden))
                        {
                            var opcion = new OpcionSeccionComida
                            {
                                SeccionComida = seccion,
                                Nombre = opcionDto.Nombre,
                                Orden = opcionDto.Orden,
                                EsPredeterminada = opcionDto.EsPredeterminada,
                                Observaciones = opcionDto.Observaciones,
                            };

                            _context.OpcionesSeccionesComidas.Add(opcion);

                            foreach (var itemDto in opcionDto.Items.OrderBy(i => i.Orden))
                            {
                                var item = new ItemOpcionComida
                                {
                                    OpcionSeccionComida = opcion,
                                    AlimentoId = itemDto.AlimentoId,
                                    Cantidad = itemDto.Cantidad,
                                    UnidadMedida = (UnidadMedida)itemDto.UnidadMedida,
                                    Indicaciones = itemDto.Indicaciones,
                                    Orden = itemDto.Orden,
                                };

                                _context.ItemsOpcionesComidas.Add(item);

                                foreach (var alternativaDto in itemDto.Alternativas)
                                {
                                    _context.AlternativasItemsComidas.Add(
                                        new AlternativaItemComida
                                        {
                                            ItemOpcionComida = item,
                                            AlimentoId = alternativaDto.AlimentoId,
                                            GrupoEquivalenciaId =
                                                alternativaDto.GrupoEquivalenciaId,
                                            Activa = alternativaDto.Activa,
                                        }
                                    );
                                }
                            }
                        }
                    }
                }

                await _context.SaveChangesAsync();
                if (transaccion is not null)
                {
                    await transaccion.CommitAsync();
                }

                return (nuevaDieta.Id, (string?)null);
            });
        }
        catch (DbUpdateException ex) when (ConcurrenciaDietaPaciente.EsVersionDuplicada(ex))
        {
            _context.ChangeTracker.Clear();

            return Error<DietaDetalleDto>(
                "Otra operación asignó esa versión de dieta. Intentá nuevamente.",
                TipoErrorDieta.Validacion
            );
        }

        if (persistencia.Error is not null)
        {
            return Error<DietaDetalleDto>(persistencia.Error, TipoErrorDieta.Validacion);
        }

        return await _dietaService.ObtenerPorIdAsync(nutricionistaId, pacienteId, persistencia.DietaId);
    }

    // ==========================================
    // ELIMINAR
    // ==========================================

    public async Task<ResultadoDieta<bool>> EliminarAsync(int nutricionistaId, int plantillaId)
    {
        var plantilla = await _context.PlantillasDietas.FirstOrDefaultAsync(p =>
            p.Id == plantillaId && p.NutricionistaId == nutricionistaId
        );

        if (plantilla is null)
        {
            return Error<bool>("Plantilla no encontrada.", TipoErrorDieta.NoEncontrado);
        }

        _context.PlantillasDietas.Remove(plantilla);

        await _context.SaveChangesAsync();

        return new ResultadoDieta<bool>
        {
            Exitoso = true,

            Datos = true,

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    // ==========================================
    // VALIDAR CONTENIDO
    // ==========================================

    private async Task<string?> ValidarContenidoAsync(
        int nutricionistaId,
        PlantillaDietaContenidoDto contenido,
        bool bloquearAlimentos = false
    )
    {
        var errorLimites = ValidarLimitesContenido(contenido);

        if (errorLimites is not null)
        {
            return errorLimites;
        }

        if (
            !ObjetivosNutricionalesValidos(
                contenido.ObjetivoCalorias,
                contenido.ObjetivoProteinas,
                contenido.ObjetivoCarbohidratos,
                contenido.ObjetivoGrasas
            )
        )
        {
            return "La plantilla contiene objetivos nutricionales diarios inválidos.";
        }
        // ======================================
        // VALIDAR ESTRUCTURA
        // ======================================

        foreach (var comida in contenido.Comidas)
        {
            if (
                !ObjetivosNutricionalesValidos(
                    comida.ObjetivoCalorias,
                    comida.ObjetivoProteinas,
                    comida.ObjetivoCarbohidratos,
                    comida.ObjetivoGrasas
                )
            )
            {
                return $"La comida '{comida.Nombre}' contiene objetivos nutricionales inválidos.";
            }
            if (!Enum.IsDefined(typeof(TipoComida), comida.Tipo))
            {
                return "La plantilla contiene un tipo de comida inválido.";
            }

            foreach (var seccion in comida.Secciones)
            {
                if (!Enum.IsDefined(typeof(TipoSeccionComida), seccion.Tipo))
                {
                    return "La plantilla contiene un tipo de sección inválido.";
                }

                if (seccion.Opciones.Count(o => o.EsPredeterminada) > 1)
                {
                    return "La plantilla contiene una sección con más de una opción predeterminada.";
                }

                foreach (var opcion in seccion.Opciones)
                {
                    foreach (var item in opcion.Items)
                    {
                        if (!Enum.IsDefined(typeof(UnidadMedida), item.UnidadMedida))
                        {
                            return "La plantilla contiene una unidad de medida inválida.";
                        }

                        if (item.Cantidad <= 0)
                        {
                            return "La plantilla contiene un ítem con una cantidad inválida.";
                        }

                        var alternativasDuplicadas = item
                            .Alternativas.GroupBy(a => a.AlimentoId)
                            .Any(g => g.Count() > 1);

                        if (alternativasDuplicadas)
                        {
                            return "La plantilla contiene alternativas duplicadas.";
                        }
                    }
                }
            }
        }

        // ======================================
        // OBTENER TODOS LOS ITEMS
        // ======================================

        var items = contenido
            .Comidas.SelectMany(c => c.Secciones)
            .SelectMany(s => s.Opciones)
            .SelectMany(o => o.Items)
            .ToList();

        var alimentosIds = items
            .Select(i => i.AlimentoId)
            .Concat(items.SelectMany(i => i.Alternativas).Select(a => a.AlimentoId))
            .Distinct()
            .ToList();
        var idsQueDebenEstarActivos = items.Select(i => i.AlimentoId)
            .Concat(items.SelectMany(i => i.Alternativas).Where(a => a.Activa).Select(a => a.AlimentoId))
            .ToHashSet();
        if (bloquearAlimentos)
        {
            await ConcurrenciaDietaPaciente.BloquearAlimentosAsync(_context, nutricionistaId, alimentosIds.ToArray());
        }

        // ======================================
        // ALIMENTOS + OWNERSHIP
        // ======================================

        var alimentos = await _context
            .Alimentos.AsNoTracking()
            .Where(a =>
                alimentosIds.Contains(a.Id) && a.NutricionistaId == nutricionistaId
            )
            .ToDictionaryAsync(a => a.Id);

        if (alimentos.Count != alimentosIds.Count || idsQueDebenEstarActivos.Any(id => !alimentos[id].Activo))
        {
            return "La plantilla utiliza uno o más alimentos inexistentes, inactivos o pertenecientes a otro nutricionista.";
        }

        // ======================================
        // GRUPOS + OWNERSHIP
        // ======================================

        var gruposIds = items
            .SelectMany(i => i.Alternativas)
            .Select(a => a.GrupoEquivalenciaId)
            .Distinct()
            .ToList();

        var grupos = await _context
            .GruposEquivalencias.AsNoTracking()
            .Where(g => gruposIds.Contains(g.Id) && g.NutricionistaId == nutricionistaId)
            .ToDictionaryAsync(g => g.Id);

        if (grupos.Count != gruposIds.Count)
        {
            return "La plantilla utiliza grupos de equivalencia que ya no están disponibles.";
        }

        // ======================================
        // MEMBRESÍAS DE EQUIVALENCIAS
        // ======================================

        var equivalencias = await _context
            .EquivalenciasAlimentos.AsNoTracking()
            .Where(e =>
                gruposIds.Contains(e.GrupoEquivalenciaId)
                && alimentosIds.Contains(e.AlimentoId)
                && e.Activa
            )
            .Select(e => new { e.GrupoEquivalenciaId, e.AlimentoId })
            .ToListAsync();

        var membresiasValidas = equivalencias
            .Select(e => (e.GrupoEquivalenciaId, e.AlimentoId))
            .ToHashSet();

        // ======================================
        // VALIDAR ITEMS Y ALTERNATIVAS
        // ======================================

        foreach (var item in items)
        {
            var alimentoOrigen = alimentos[item.AlimentoId];

            if ((UnidadMedida)item.UnidadMedida != alimentoOrigen.UnidadBase)
            {
                return $"La unidad de medida del alimento '{alimentoOrigen.Nombre}' ya no coincide con su unidad base.";
            }

            if (alimentoOrigen.CantidadBase <= 0)
            {
                return $"El alimento '{alimentoOrigen.Nombre}' no posee una cantidad base válida.";
            }

            foreach (var alternativa in item.Alternativas)
            {
                if (!alternativa.Activa)
                {
                    continue;
                }

                var alimentoDestino = alimentos[alternativa.AlimentoId];

                var grupo = grupos[alternativa.GrupoEquivalenciaId];

                if (alimentoOrigen.Id == alimentoDestino.Id)
                {
                    return "La plantilla contiene un alimento como alternativa de sí mismo.";
                }

                if (!grupo.Activo)
                {
                    return $"El grupo de equivalencias '{grupo.Nombre}' está inactivo.";
                }

                if (!Enum.IsDefined(grupo.Criterio))
                {
                    return $"El grupo '{grupo.Nombre}' posee un criterio inválido.";
                }

                if (
                    !membresiasValidas.Contains((grupo.Id, alimentoOrigen.Id))
                    || !membresiasValidas.Contains((grupo.Id, alimentoDestino.Id))
                )
                {
                    return $"Los alimentos '{alimentoOrigen.Nombre}' y '{alimentoDestino.Nombre}' ya no pertenecen al mismo grupo de equivalencias seleccionado.";
                }

                if (alimentoDestino.CantidadBase <= 0)
                {
                    return $"El alimento '{alimentoDestino.Nombre}' no posee una cantidad base válida.";
                }

                var valorOrigen = CalculadoraEquivalencias.ObtenerValorCriterio(
                    alimentoOrigen,
                    grupo.Criterio
                );

                var valorDestino = CalculadoraEquivalencias.ObtenerValorCriterio(
                    alimentoDestino,
                    grupo.Criterio
                );

                if (
                    !valorOrigen.HasValue
                    || valorOrigen.Value <= 0
                    || !valorDestino.HasValue
                    || valorDestino.Value <= 0
                )
                {
                    return $"No se puede calcular la equivalencia entre '{alimentoOrigen.Nombre}' y '{alimentoDestino.Nombre}'.";
                }
            }
        }

        return null;
    }

    // ==========================================
    // MAPEAR CONTENIDO
    // ==========================================

    private static PlantillaDietaContenidoDto MapearContenido(Dieta dieta)
    {
        return new PlantillaDietaContenidoDto
        {
            ObservacionesGenerales = dieta.ObservacionesGenerales,

            // ======================================
            // OBJETIVOS NUTRICIONALES DIARIOS
            // ======================================

            ObjetivoCalorias = dieta.ObjetivoCalorias,

            ObjetivoProteinas = dieta.ObjetivoProteinas,

            ObjetivoCarbohidratos = dieta.ObjetivoCarbohidratos,

            ObjetivoGrasas = dieta.ObjetivoGrasas,

            // ======================================
            // COMIDAS
            // ======================================

            Comidas = dieta
                .Comidas.OrderBy(c => c.Orden).ThenBy(c => c.Id)
                .Select(c => new PlantillaComidaDto
                {
                    Nombre = c.Nombre,

                    Tipo = (int)c.Tipo,

                    Orden = c.Orden,

                    Observaciones = c.Observaciones,

                    // Objetivos nutricionales de la comida

                    ObjetivoCalorias = c.ObjetivoCalorias,

                    ObjetivoProteinas = c.ObjetivoProteinas,

                    ObjetivoCarbohidratos = c.ObjetivoCarbohidratos,

                    ObjetivoGrasas = c.ObjetivoGrasas,

                    Secciones = c
                        .Secciones.OrderBy(s => s.Orden).ThenBy(s => s.Id)
                        .Select(s => new PlantillaSeccionDto
                        {
                            Nombre = s.Nombre,

                            Tipo = (int)s.Tipo,

                            Orden = s.Orden,

                            Observaciones = s.Observaciones,

                            Opciones = s
                                .Opciones.OrderBy(o => o.Orden).ThenBy(o => o.Id)
                                .Select(o => new PlantillaOpcionDto
                                {
                                    Nombre = PresentacionMenu.Nombre(o.Nombre, o.Orden),

                                    Orden = o.Orden,

                                    EsPredeterminada = o.EsPredeterminada,

                                    Observaciones = o.Observaciones,

                                    Items = o
                                        .Items.OrderBy(i => i.Orden).ThenBy(i => i.Id)
                                        .Select(i => new PlantillaItemDto
                                        {
                                            AlimentoId = i.AlimentoId,

                                            Cantidad = i.Cantidad,

                                            UnidadMedida = (int)i.UnidadMedida,

                                            Indicaciones = i.Indicaciones,

                                            Orden = i.Orden,

                                            Alternativas = i
                                                .Alternativas.OrderBy(a => a.Id).Select(
                                                    a => new PlantillaAlternativaDto
                                                    {
                                                        AlimentoId = a.AlimentoId,

                                                        GrupoEquivalenciaId = a.GrupoEquivalenciaId,

                                                        Activa = a.Activa,
                                                    }
                                                )
                                                .ToList(),
                                        })
                                        .ToList(),
                                })
                                .ToList(),
                        })
                        .ToList(),
                })
                .ToList(),

            // ======================================
            // HIDRATACIÓN
            // ======================================

            Hidratacion = dieta.Hidratacion is null
                ? null
                : new PlantillaHidratacionDto
                {
                    MililitrosDiarios = dieta.Hidratacion.MililitrosDiarios,

                    VasosDiarios = dieta.Hidratacion.VasosDiarios,

                    Observaciones = dieta.Hidratacion.Observaciones,
                },

            // ======================================
            // SUPLEMENTACIÓN
            // ======================================

            Suplementacion = dieta.Suplementacion is null
                ? null
                : new PlantillaSuplementacionDto
                {
                    ObservacionesGenerales = dieta.Suplementacion.ObservacionesGenerales,

                    Items = dieta
                        .Suplementacion.Items.OrderBy(i => i.Orden).ThenBy(i => i.Id)
                        .Select(i => new PlantillaItemSuplementacionDto
                        {
                            Nombre = i.Nombre,

                            Cantidad = i.Cantidad,

                            Unidad = i.Unidad,

                            Momento = i.Momento,

                            Indicaciones = i.Indicaciones,

                            Orden = i.Orden,
                        })
                        .ToList(),
                },
        };
    }

    // ==========================================
    // MAPEAR RESPUESTAS
    // ==========================================

    private static PlantillaDietaDetalleDto MapearDetalle(
        PlantillaDieta plantilla,
        PlantillaDietaContenidoDto contenido
    )
    {
        return new PlantillaDietaDetalleDto
        {
            Id = plantilla.Id,

            Nombre = plantilla.Nombre,

            Descripcion = plantilla.Descripcion,

            Contenido = contenido,

            FechaCreacion = plantilla.FechaCreacion,

            FechaActualizacion = plantilla.FechaActualizacion,
        };
    }

    // Las colecciones omitidas se inicializan vacías en el DTO. Las nulas o mal
    // formadas invalidan el resumen completo, igual que en EstructuraValida.
    internal IQueryable<PlantillaDietaListadoDto> ConsultarListado(int nutricionistaId) =>
        _context.Database.SqlQuery<PlantillaDietaListadoDto>($"""
            SELECT p."Id", p."Nombre", p."Descripcion", p."FechaCreacion", p."FechaActualizacion",
                   COALESCE(jsonb_array_length(v.datos -> 'comidas'), 0) AS "CantidadComidas",
                   (v.datos ->> 'objetivoCalorias')::numeric AS "ObjetivoCalorias",
                   (v.datos ->> 'objetivoProteinas')::numeric AS "ObjetivoProteinas",
                   (v.datos ->> 'objetivoCarbohidratos')::numeric AS "ObjetivoCarbohidratos",
                   (v.datos ->> 'objetivoGrasas')::numeric AS "ObjetivoGrasas"
            FROM "PlantillasDietas" AS p
            LEFT JOIN LATERAL (
                SELECT p."ContenidoJson" AS datos
                WHERE jsonb_typeof(p."ContenidoJson") = 'object'
                  AND NOT jsonb_path_exists(p."ContenidoJson", {ContenidoInvalido}::jsonpath)
                OFFSET 0
            ) AS v ON TRUE
            WHERE p."NutricionistaId" = {nutricionistaId}
            ORDER BY p."FechaCreacion" DESC
            """);

    // JSONPath se arma una sola vez con los campos del DTO. Una propiedad omitida
    // conserva su valor por defecto. Un tipo incompatible invalida todo el resumen.
    private static readonly string ContenidoInvalido = CrearFiltroContenidoInvalido();

    private static string CrearFiltroContenidoInvalido()
    {
        static string Texto(string campo) =>
            $"(@.{campo}.type() != \"null\" && @.{campo}.type() != \"string\")";

        static string Entero(string campo) =>
            $"(@.{campo}.type() != \"number\" || @.{campo} < -2147483648 || @.{campo} > 2147483647 || @.{campo} != @.{campo}.floor())";

        static string DecimalInvalido(string campo) =>
            $"(@.{campo}.type() != \"number\" || @.{campo}.abs() > 79228162514264337593543950335)";

        static string Opcional(string campo, string invalido) =>
            $"(@.{campo}.type() != \"null\" && {invalido})";

        static string Lista(string campo, string invalido) =>
            $"(@.{campo}.type() != \"array\" || exists(@.{campo}[*] ? (@.type() != \"object\" || {invalido})))";

        var objetivos = string.Join(" || ", new[] {
            "objetivoCalorias", "objetivoProteinas", "objetivoCarbohidratos", "objetivoGrasas"
        }.Select(c => Opcional(c, DecimalInvalido(c))));

        var alternativas = Lista("alternativas",
            $"{Entero("alimentoId")} || {Entero("grupoEquivalenciaId")} || @.activa.type() != \"boolean\"");
        var items = Lista("items",
            $"{Entero("alimentoId")} || {DecimalInvalido("cantidad")} || {Entero("unidadMedida")} || " +
            $"{Texto("indicaciones")} || {Entero("orden")} || {alternativas}");
        var comun = $"{Texto("nombre")} || {Texto("observaciones")} || {Entero("orden")}";
        var opciones = Lista("opciones", $"{comun} || @.esPredeterminada.type() != \"boolean\" || {items}");
        var secciones = Lista("secciones", $"{comun} || {Entero("tipo")} || {opciones}");
        var comidas = Lista("comidas", $"{comun} || {Entero("tipo")} || {objetivos} || {secciones}");
        var suplementos = Lista("items",
            $"{Texto("nombre")} || {Opcional("cantidad", DecimalInvalido("cantidad"))} || {Texto("unidad")} || " +
            $"{Texto("momento")} || {Texto("indicaciones")} || {Entero("orden")}");
        var hidratacion = Opcional("hidratacion",
            $"(@.hidratacion.type() != \"object\" || exists(@.hidratacion ? ({Texto("observaciones")} || " +
            $"{Opcional("vasosDiarios", Entero("vasosDiarios"))} || {Opcional("mililitrosDiarios", Entero("mililitrosDiarios"))})))");
        var suplementacion = Opcional("suplementacion",
            $"(@.suplementacion.type() != \"object\" || exists(@.suplementacion ? ({Texto("observacionesGenerales")} || {suplementos})))");

        return $"strict $ ? ({Texto("observacionesGenerales")} || {objetivos} || {comidas} || {hidratacion} || {suplementacion})";
    }

    private static PlantillaDietaListadoDto MapearListado(
     PlantillaDieta plantilla)
    {
        var contenido = Deserializar(plantilla.ContenidoJson);

        return new PlantillaDietaListadoDto
        {
            Id = plantilla.Id,

            Nombre = plantilla.Nombre,

            Descripcion = plantilla.Descripcion,

            CantidadComidas = contenido?.Comidas.Count ?? 0,

            ObjetivoCalorias = contenido?.ObjetivoCalorias,

            ObjetivoProteinas = contenido?.ObjetivoProteinas,

            ObjetivoCarbohidratos = contenido?.ObjetivoCarbohidratos,

            ObjetivoGrasas = contenido?.ObjetivoGrasas,

            FechaCreacion = plantilla.FechaCreacion,

            FechaActualizacion = plantilla.FechaActualizacion,
        };
    }
    // ==========================================
    // JSON
    // ==========================================

    private static PlantillaDietaContenidoDto? Deserializar(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            var contenido =
                JsonSerializer.Deserialize<PlantillaDietaContenidoDto>(
                    json,
                    JsonOptions
                );

            if (contenido is null || !EstructuraValida(contenido))
            {
                return null;
            }

            foreach (var opcion in contenido.Comidas.SelectMany(c => c.Secciones).SelectMany(s => s.Opciones))
            {
                opcion.Nombre = PresentacionMenu.Nombre(opcion.Nombre, opcion.Orden);
            }

            return contenido;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool EstructuraValida(
    PlantillaDietaContenidoDto contenido)
    {
        if (contenido.Comidas is null)
        {
            return false;
        }

        foreach (var comida in contenido.Comidas)
        {
            if (comida is null || comida.Secciones is null)
            {
                return false;
            }

            foreach (var seccion in comida.Secciones)
            {
                if (seccion is null || seccion.Opciones is null)
                {
                    return false;
                }

                foreach (var opcion in seccion.Opciones)
                {
                    if (opcion is null || opcion.Items is null)
                    {
                        return false;
                    }

                    foreach (var item in opcion.Items)
                    {
                        if (item is null
                            || item.Alternativas is null
                            || item.Alternativas.Any(a => a is null))
                        {
                            return false;
                        }
                    }
                }
            }
        }

        if (contenido.Suplementacion is not null
            && (contenido.Suplementacion.Items is null
                || contenido.Suplementacion.Items.Any(i => i is null)))
        {
            return false;
        }

        return true;
    }

    // ==========================================
    // STRING
    // ==========================================

    private async Task<string?> ValidarGuardadoAsync(
    int nutricionistaId,
    GuardarPlantillaDietaDto dto
)
    {
        if (string.IsNullOrWhiteSpace(dto.Nombre))
        {
            return "El nombre de la plantilla es obligatorio.";
        }

        if (dto.Nombre.Trim().Length > 150)
        {
            return "El nombre no puede superar los 150 caracteres.";
        }

        if (dto.Descripcion?.Trim().Length > 500)
        {
            return "La descripción no puede superar los 500 caracteres.";
        }

        var contenido = dto.Contenido;

        if (contenido is null || !EstructuraValida(contenido))
        {
            return "La estructura de la plantilla no es válida.";
        }

        var existeNutricionista = await _context.Nutricionistas
            .AsNoTracking()
            .AnyAsync(n => n.Id == nutricionistaId);

        if (!existeNutricionista)
        {
            return "El nutricionista no existe.";
        }

        var errorCampos = ValidarCamposContenido(contenido);

        if (errorCampos is not null)
        {
            return errorCampos;
        }

        return await ValidarContenidoAsync(
            nutricionistaId,
            contenido
        );
    }

    private static string? ValidarLimitesContenido(
    PlantillaDietaContenidoDto contenido
)
    {
        if (contenido.Comidas.Count > 20)
        {
            return "La plantilla no puede superar las 20 comidas.";
        }

        var totalItems = 0;
        var totalAlternativas = 0;

        foreach (var comida in contenido.Comidas)
        {
            if (comida.Secciones.Count > 20)
            {
                return "Una comida no puede superar las 20 secciones.";
            }

            foreach (var seccion in comida.Secciones)
            {
                if (seccion.Opciones.Count > 20)
                {
                    return "Una sección no puede superar las 20 opciones.";
                }

                foreach (var opcion in seccion.Opciones)
                {
                    if (opcion.Items.Count > 50)
                    {
                        return "Una opción no puede superar los 50 alimentos.";
                    }

                    totalItems += opcion.Items.Count;

                    if (totalItems > 2000)
                    {
                        return "La plantilla no puede superar los 2000 ítems.";
                    }

                    foreach (var item in opcion.Items)
                    {
                        if (item.Alternativas.Count > 20)
                        {
                            return "Un alimento no puede superar las 20 alternativas.";
                        }

                        totalAlternativas += item.Alternativas.Count;

                        if (totalAlternativas > 5000)
                        {
                            return "La plantilla supera el límite total de alternativas.";
                        }
                    }
                }
            }
        }

        if (contenido.Suplementacion?.Items.Count > 50)
        {
            return "La plantilla no puede superar los 50 suplementos.";
        }

        return null;
    }
    private static string? ValidarCamposContenido(
    PlantillaDietaContenidoDto contenido
)
    {
        if (contenido.ObservacionesGenerales?.Length > 3000)
        {
            return "Las observaciones generales superan el límite permitido.";
        }

        foreach (var comida in contenido.Comidas)
        {
            var usaMenusCompletos = comida.Secciones.Count == 1
                && comida.Secciones[0].Tipo == (int)TipoSeccionComida.General;
            if (!NombreValido(comida.Nombre, 100)
                || !OrdenValido(comida.Orden, usaMenusCompletos)
                || comida.Observaciones?.Length > 1000)
            {
                return "La plantilla contiene datos de comida inválidos.";
            }

            foreach (var seccion in comida.Secciones)
            {
                if (!NombreValido(seccion.Nombre, 100)
                    || !OrdenValido(seccion.Orden)
                    || seccion.Observaciones?.Length > 1000)
                {
                    return "La plantilla contiene una sección inválida.";
                }

                foreach (var opcion in seccion.Opciones)
                {
                    if (!NombreValido(opcion.Nombre, 100)
                        || !OrdenValido(opcion.Orden, usaMenusCompletos)
                        || opcion.Observaciones?.Length > 1000)
                    {
                        return "La plantilla contiene una opción inválida.";
                    }

                    foreach (var item in opcion.Items)
                    {
                        if (item.AlimentoId <= 0
                            || item.Cantidad < 0.01m
                            || item.Cantidad > (usaMenusCompletos ? 99999999.99m : 999999m)
                            || decimal.Round(item.Cantidad, 2) != item.Cantidad
                            || !OrdenValido(item.Orden, usaMenusCompletos)
                            || item.Indicaciones?.Length > 1000)
                        {
                            return "La plantilla contiene un ítem alimenticio inválido.";
                        }

                        foreach (var alternativa in item.Alternativas)
                        {
                            if (alternativa.AlimentoId <= 0
                                || alternativa.GrupoEquivalenciaId <= 0)
                            {
                                return "La plantilla contiene una alternativa inválida.";
                            }
                        }
                    }
                }
            }
        }

        if (contenido.Hidratacion is not null)
        {
            var hidratacion = contenido.Hidratacion;

            if (hidratacion.MililitrosDiarios is < 1 or > 20000
                || hidratacion.VasosDiarios is < 1 or > 100
                || hidratacion.Observaciones?.Length > 1000)
            {
                return "La plantilla contiene datos de hidratación inválidos.";
            }
        }

        if (contenido.Suplementacion is not null)
        {
            var suplementacion = contenido.Suplementacion;

            if (suplementacion.ObservacionesGenerales?.Length > 1000)
            {
                return "Las observaciones de suplementación son inválidas.";
            }

            foreach (var item in suplementacion.Items)
            {
                if (!NombreValido(item.Nombre, 150)
                    || item.Cantidad is < 0.01m or > 99999999.99m
                    || (
                        item.Cantidad.HasValue
                        && decimal.Round(item.Cantidad.Value, 2)
                            != item.Cantidad.Value
                    )
                    || item.Unidad?.Length > 50
                    || item.Momento?.Length > 150
                    || item.Indicaciones?.Length > 1000
                    || !OrdenValido(item.Orden))
                {
                    return "La plantilla contiene un suplemento inválido.";
                }
            }
        }

        return null;
    }

    private static bool NombreValido(
        string? nombre,
        int longitudMaxima
    )
    {
        return !string.IsNullOrWhiteSpace(nombre)
            && nombre.Length <= longitudMaxima;
    }

    private static bool OrdenValido(int orden, bool usaMenusCompletos = false)
    {
        return usaMenusCompletos ? orden >= 0 : orden >= 1 && orden <= 100;
    }


    private static string? Limpiar(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        return valor.Trim();
    }

    private static bool ObjetivosNutricionalesValidos(
      params decimal?[] valores
  )
    {
        return valores.All(valor =>
            !valor.HasValue
            || (
                valor.Value >= 0m
                && valor.Value <= 99999999.99m
                && decimal.Round(valor.Value, 2) == valor.Value
            )
        );
    }

    // ==========================================
    // ERROR
    // ==========================================

    private static ResultadoDieta<T> Error<T>(string mensaje, TipoErrorDieta tipo)
    {
        return new ResultadoDieta<T>
        {
            Exitoso = false,

            Error = mensaje,

            TipoError = tipo,
        };
    }
}
