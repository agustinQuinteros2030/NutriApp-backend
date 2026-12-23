using Microsoft.EntityFrameworkCore;
using NutriApi.Calculos;
using NutriApi.DTOs.Dietas;
using NutriApi.Services.RegistroDiario;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Dietas;

namespace NutriApi.Services.Dietas;

public partial class DietaService : IDietaService
{
    private readonly NutriAppDbContext _context;
    private readonly TimeProvider _reloj;

    public DietaService(NutriAppDbContext context, TimeProvider? reloj = null)
    {
        _context = context;
        _reloj = reloj ?? TimeProvider.System;
    }

    // ==========================================
    // CREAR
    // ==========================================

    public async Task<ResultadoDieta<DietaDetalleDto>> CrearAsync(
        int nutricionistaId,
        int pacienteId,
        CrearDietaDto dto
    )
    {
        var pacienteExiste = await _context
            .Pacientes.AsNoTracking()
            .AnyAsync(p => p.Id == pacienteId && p.NutricionistaId == nutricionistaId);

        if (!pacienteExiste)
        {
            return DietaNoEncontrada("Paciente no encontrado.");
        }

        if (dto.FechaFin.HasValue && dto.FechaFin.Value < dto.FechaInicio)
        {
            return ErrorValidacion("La fecha de fin no puede ser anterior a la fecha de inicio.");
        }

        var estrategia = _context.Database.CreateExecutionStrategy();

        try
        {
            return await estrategia.ExecuteAsync(async () =>
            {
                _context.ChangeTracker.Clear();

                await using var transaccion = await ConcurrenciaDietaPaciente.IniciarTransaccionPacienteAsync(
                    _context,
                    pacienteId
                );
                var siguienteVersion = await ConcurrenciaDietaPaciente.ObtenerSiguienteVersionConPacienteBloqueadoAsync(
                    _context, pacienteId, CancellationToken.None
                );

                var dieta = new Dieta
                {
                    PacienteId = pacienteId,
                    Nombre = dto.Nombre.Trim(),
                    Descripcion = dto.Descripcion?.Trim(),
                    Version = siguienteVersion,
                    FechaInicio = dto.FechaInicio,
                    FechaFin = dto.FechaFin,
                    Estado = EstadoDieta.Borrador,
                    ObservacionesGenerales = dto.ObservacionesGenerales?.Trim(),
                    FechaCreacion = DateTime.UtcNow,
                };

                _context.Dietas.Add(dieta);

                await _context.SaveChangesAsync();
                if (transaccion is not null)
                {
                    await transaccion.CommitAsync();
                }

                return new ResultadoDieta<DietaDetalleDto>
                {
                    Exitoso = true,
                    Datos = MapearDetalle(dieta, 0),
                    TipoError = TipoErrorDieta.Ninguno,
                };
            });
        }
        catch (DbUpdateException ex) when (ConcurrenciaDietaPaciente.EsVersionDuplicada(ex))
        {
            return ErrorValidacion(
                "No se pudo asignar una versión única a la dieta. Intentá nuevamente."
            );
        }
    }

    // ==========================================
    // LISTAR DIETAS DEL PACIENTE
    // ==========================================

    public async Task<ResultadoDieta<List<DietaListadoDto>>> ObtenerTodasAsync(
    int nutricionistaId,
    int pacienteId
)
    {
        // ==========================================
        // VALIDAR PERTENENCIA Y OBTENER DIETAS
        // ==========================================

        var resultado = await _context
            .Pacientes.AsNoTracking()
            .Where(p =>
                p.Id == pacienteId
                && p.NutricionistaId == nutricionistaId
            )
            .Select(p => new
            {
                Dietas = p.Dietas
                    .OrderByDescending(d => d.Version)
                    .Select(d => new DietaListadoDto
                    {
                        Id = d.Id,

                        Nombre = d.Nombre,

                        Version = d.Version,

                        Estado = d.Estado.ToString(),

                        FechaInicio = d.FechaInicio,

                        FechaFin = d.FechaFin,

                        FechaActivacionProgramada =
                            d.FechaActivacionProgramada,

                        CantidadComidas = d.Comidas.Count,

                        FechaCreacion = d.FechaCreacion,

                        ObjetivoCalorias = d.ObjetivoCalorias,

                        ObjetivoProteinas = d.ObjetivoProteinas,

                        ObjetivoCarbohidratos =
                            d.ObjetivoCarbohidratos,

                        ObjetivoGrasas = d.ObjetivoGrasas,
                    })
                    .ToList(),
            })
            .AsSingleQuery()
            .SingleOrDefaultAsync();

        // ==========================================
        // PACIENTE INEXISTENTE O AJENO
        // ==========================================

        if (resultado is null)
        {
            return new ResultadoDieta<List<DietaListadoDto>>
            {
                Exitoso = false,

                Error = "Paciente no encontrado.",

                TipoError = TipoErrorDieta.NoEncontrado,
            };
        }

        // ==========================================
        // RESPUESTA
        // ==========================================

        return new ResultadoDieta<List<DietaListadoDto>>
        {
            Exitoso = true,

            Datos = resultado.Dietas,

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    public Task<ResultadoDieta<DietaDetalleDto>>
    ActualizarObjetivosNutricionalesAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        ActualizarObjetivosNutricionalesDto dto
    )
    {
        return ModificarDatosDietaAsync(
            nutricionistaId,
            pacienteId,
            dietaId,
            "No se pueden modificar los objetivos de una dieta archivada.",
            dieta =>
            {
                var valores = new decimal?[]
                {
                dto.ObjetivoCalorias,
                dto.ObjetivoProteinas,
                dto.ObjetivoCarbohidratos,
                dto.ObjetivoGrasas,
                };

                if (
                    valores.Any(valor =>
                        valor.HasValue
                        && (
                            valor.Value < 0m
                            || valor.Value > 99999999.99m
                        )
                    )
                )
                {
                    return "Los objetivos deben estar entre "
                        + "0 y 99999999.99.";
                }

                dieta.ObjetivoCalorias = dto.ObjetivoCalorias;

                dieta.ObjetivoProteinas = dto.ObjetivoProteinas;

                dieta.ObjetivoCarbohidratos = dto.ObjetivoCarbohidratos;

                dieta.ObjetivoGrasas = dto.ObjetivoGrasas;

                return null;
            }, protegerObjetivosPlanificados: true
        );
    }

    // ==========================================
    // DETALLE
    // ==========================================

    public async Task<ResultadoDieta<DietaDetalleDto>> ObtenerPorIdAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId
    )
    {
        /*
         * Para obtener los totales del plan
         * necesitamos llegar hasta el alimento:
         *
         * Dieta
         * -> Comidas
         * -> Secciones
         * -> Opciones predeterminadas
         * -> Items
         * -> Alimento
         */

        var dieta = await _context
            .Dietas.AsNoTracking()
            .Include(d => d.Comidas)
                .ThenInclude(c => c.Secciones)
                    .ThenInclude(s => s.Opciones.Where(o => o.EsPredeterminada))
                        .ThenInclude(o => o.Items)
                            .ThenInclude(i => i.Alimento)
            .Where(d =>
                d.Id == dietaId
                && d.PacienteId == pacienteId
                && d.Paciente.NutricionistaId == nutricionistaId
            )
            .AsSplitQuery()
            .FirstOrDefaultAsync();

        if (dieta is null)
        {
            return DietaNoEncontrada();
        }

        return new ResultadoDieta<DietaDetalleDto>
        {
            Exitoso = true,

            Datos = MapearDetalle(dieta, dieta.Comidas.Count),

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    public async Task<ResultadoDieta<DietaEditorDto>> ObtenerEditorAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        CancellationToken cancellationToken = default
    )
    {
        var consulta = ConsultarDietaEditor(nutricionistaId, pacienteId, dietaId)
            .AsNoTrackingWithIdentityResolution();

        var dieta = _context.Database.IsRelational()
            ? await ConcurrenciaDietaPaciente.LeerInstantaneaAsync(
                _context,
                () => consulta.FirstOrDefaultAsync(cancellationToken),
                cancellationToken
            )
            : await consulta.FirstOrDefaultAsync(cancellationToken);

        if (dieta is null || TieneReferenciasDeOtroCatalogo(dieta, nutricionistaId))
        {
            return new ResultadoDieta<DietaEditorDto>
            {
                Error = "Dieta no encontrada.",
                TipoError = TipoErrorDieta.NoEncontrado
            };
        }

        return new ResultadoDieta<DietaEditorDto>
        {
            Exitoso = true,
            Datos = ProyectarEditor(dieta)
        };
    }

    private IQueryable<Dieta> ConsultarDietaEditor(int nutricionistaId, int pacienteId, int dietaId, bool incluirPlanificacion = true)
    {
        var consulta = _context.Dietas
            .Where(d =>
                d.Id == dietaId
                && d.PacienteId == pacienteId
                && d.Paciente.NutricionistaId == nutricionistaId
            )
            .Include(d => d.Hidratacion)
            .Include(d => d.Suplementacion)
                .ThenInclude(s => s!.Items)
            .Include(d => d.Comidas)
                .ThenInclude(c => c.Secciones)
                    .ThenInclude(s => s.Opciones)
                        .ThenInclude(o => o.Items)
                            .ThenInclude(i => i.Alimento)
            .Include(d => d.Comidas)
                .ThenInclude(c => c.Secciones)
                    .ThenInclude(s => s.Opciones)
                        .ThenInclude(o => o.Items)
                            .ThenInclude(i => i.Alternativas)
                                .ThenInclude(a => a.Alimento)
            .Include(d => d.Comidas)
                .ThenInclude(c => c.Secciones)
                    .ThenInclude(s => s.Opciones)
                        .ThenInclude(o => o.Items)
                            .ThenInclude(i => i.Alternativas)
                                .ThenInclude(a => a.GrupoEquivalencia)
            .AsSplitQuery();
        return incluirPlanificacion
            ? consulta.Include(d => d.PlanificacionNutricional).ThenInclude(p => p!.Comidas)
            : consulta;
    }

    private static bool TieneReferenciasDeOtroCatalogo(Dieta dieta, int nutricionistaId)
    {
        return ItemsDelEditor(dieta).Any(i =>
                (i.Alimento is not null && i.Alimento.NutricionistaId != nutricionistaId)
                || i.Alternativas.Any(a =>
                    a.Alimento?.NutricionistaId != nutricionistaId
                    || a.GrupoEquivalencia?.NutricionistaId != nutricionistaId
                )
            );
    }

    private static IEnumerable<ItemOpcionComida> ItemsDelEditor(Dieta dieta) => dieta.Comidas
        .SelectMany(c => c.Secciones)
        .SelectMany(s => s.Opciones)
        .SelectMany(o => o.Items);

    // ==========================================
    // EDITAR
    // ==========================================

    public Task<ResultadoDieta<DietaDetalleDto>> EditarAsync(
    int nutricionistaId,
    int pacienteId,
    int dietaId,
    EditarDietaDto dto
)
    {
        return ModificarDatosDietaAsync(
            nutricionistaId,
            pacienteId,
            dietaId,
            "No se puede editar una dieta archivada.",
            dieta =>
            {
                if (
                    dto.FechaFin.HasValue
                    && dto.FechaFin.Value < dto.FechaInicio
                )
                {
                    return "La fecha de fin no puede ser anterior "
                        + "a la fecha de inicio.";
                }

                dieta.Nombre = dto.Nombre.Trim();

                dieta.Descripcion = dto.Descripcion?.Trim();

                dieta.FechaInicio = dto.FechaInicio;

                dieta.FechaFin = dto.FechaFin;

                dieta.ObservacionesGenerales =
                    dto.ObservacionesGenerales?.Trim();

                return null;
            }
        );
    }

    public Task<ResultadoDieta<DietaDetalleDto>> DuplicarAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId
    )
    {
        return CopiarDietaInternamenteAsync(nutricionistaId, pacienteId, dietaId, pacienteId);
    }

    public async Task<ResultadoDieta<DietaDetalleDto>> CopiarAOtroPacienteAsync(
        int nutricionistaId,
        int pacienteOrigenId,
        int dietaId,
        int pacienteDestinoId
    )
    {
        if (pacienteOrigenId == pacienteDestinoId)
        {
            return ErrorValidacion("Para el mismo paciente utilizá la opción de duplicar dieta.");
        }

        return await CopiarDietaInternamenteAsync(
            nutricionistaId,
            pacienteOrigenId,
            dietaId,
            pacienteDestinoId
        );
    }

    private async Task<ResultadoDieta<DietaDetalleDto>> CopiarDietaInternamenteAsync(
        int nutricionistaId,
        int pacienteOrigenId,
        int dietaId,
        int pacienteDestinoId
    )
    {
        if (pacienteOrigenId != pacienteDestinoId)
        {
            var destinoValido = await _context
                .Pacientes.AsNoTracking()
                .AnyAsync(p => p.Id == pacienteDestinoId && p.NutricionistaId == nutricionistaId);

            if (!destinoValido)
            {
                return DietaNoEncontrada("Paciente destino no encontrado.");
            }
        }

        var origen = await ConcurrenciaDietaPaciente.LeerInstantaneaAsync(
            _context,
            () => ConsultarDietaEditor(nutricionistaId, pacienteOrigenId, dietaId, incluirPlanificacion: false)
                .AsNoTrackingWithIdentityResolution()
                .FirstOrDefaultAsync()
        );

        if (origen is null || TieneReferenciasDeOtroCatalogo(origen, nutricionistaId))
        {
            return DietaNoEncontrada();
        }

        var estrategia = _context.Database.CreateExecutionStrategy();
        int nuevaDietaId;

        try
        {
            nuevaDietaId = await estrategia.ExecuteAsync(async () =>
            {
                _context.ChangeTracker.Clear();

                await using var transaccion = await ConcurrenciaDietaPaciente.IniciarTransaccionPacienteAsync(
                    _context, pacienteDestinoId
                );
                var version = await ConcurrenciaDietaPaciente.ObtenerSiguienteVersionConPacienteBloqueadoAsync(
                    _context, pacienteDestinoId, CancellationToken.None
                );

                var nuevaDieta = new Dieta
                {
                    PacienteId = pacienteDestinoId,
                    Nombre = origen.Nombre,
                    Descripcion = origen.Descripcion,
                    Version = version,
                    FechaInicio = origen.FechaInicio,
                    FechaFin = origen.FechaFin,
                    Estado = EstadoDieta.Borrador,
                    ObservacionesGenerales = origen.ObservacionesGenerales,

                    ObjetivoCalorias = origen.ObjetivoCalorias,
                    ObjetivoProteinas = origen.ObjetivoProteinas,
                    ObjetivoCarbohidratos = origen.ObjetivoCarbohidratos,
                    ObjetivoGrasas = origen.ObjetivoGrasas,

                    FechaCreacion = DateTime.UtcNow,
                };

                _context.Dietas.Add(nuevaDieta);

                if (origen.Hidratacion is not null)
                {
                    _context.HidratacionesDietas.Add(
                        new HidratacionDieta
                        {
                            Dieta = nuevaDieta,
                            MililitrosDiarios = origen.Hidratacion.MililitrosDiarios,
                            VasosDiarios = origen.Hidratacion.VasosDiarios,
                            Observaciones = origen.Hidratacion.Observaciones,
                        }
                    );
                }

                if (origen.Suplementacion is not null)
                {
                    var nuevaSuplementacion = new SuplementacionDieta
                    {
                        Dieta = nuevaDieta,
                        ObservacionesGenerales = origen.Suplementacion.ObservacionesGenerales,
                    };

                    _context.SuplementacionesDietas.Add(nuevaSuplementacion);

                    foreach (var item in origen.Suplementacion.Items.OrderBy(i => i.Orden).ThenBy(i => i.Id))
                    {
                        _context.ItemsSuplementacion.Add(
                            new ItemSuplementacion
                            {
                                SuplementacionDieta = nuevaSuplementacion,
                                Nombre = item.Nombre,
                                Cantidad = item.Cantidad,
                                Unidad = item.Unidad,
                                Momento = item.Momento,
                                Indicaciones = item.Indicaciones,
                                Orden = item.Orden,
                            }
                        );
                    }
                }

                foreach (var comida in origen.Comidas.OrderBy(c => c.Orden).ThenBy(c => c.Id))
                {
                    var nuevaComida = new Comida
                    {
                        Dieta = nuevaDieta,
                        Nombre = comida.Nombre,
                        Tipo = comida.Tipo,
                        Orden = comida.Orden,
                        Observaciones = comida.Observaciones,

                        ObjetivoCalorias = comida.ObjetivoCalorias,
                        ObjetivoProteinas = comida.ObjetivoProteinas,
                        ObjetivoCarbohidratos = comida.ObjetivoCarbohidratos,
                        ObjetivoGrasas = comida.ObjetivoGrasas,
                    };

                    _context.Comidas.Add(nuevaComida);

                    foreach (var seccion in comida.Secciones.OrderBy(s => s.Orden).ThenBy(s => s.Id))
                    {
                        var nuevaSeccion = new SeccionComida
                        {
                            Comida = nuevaComida,
                            Nombre = seccion.Nombre,
                            Tipo = seccion.Tipo,
                            Orden = seccion.Orden,
                            Observaciones = seccion.Observaciones,
                        };

                        _context.SeccionesComidas.Add(nuevaSeccion);

                        foreach (var opcion in seccion.Opciones.OrderBy(o => o.Orden).ThenBy(o => o.Id))
                        {
                            var nuevaOpcion = new OpcionSeccionComida
                            {
                                SeccionComida = nuevaSeccion,
                                Nombre = opcion.Nombre,
                                Orden = opcion.Orden,
                                EsPredeterminada = opcion.EsPredeterminada,
                                Observaciones = opcion.Observaciones,
                            };

                            _context.OpcionesSeccionesComidas.Add(nuevaOpcion);

                            foreach (var item in opcion.Items.OrderBy(i => i.Orden).ThenBy(i => i.Id))
                            {
                                var nuevoItem = new ItemOpcionComida
                                {
                                    OpcionSeccionComida = nuevaOpcion,
                                    AlimentoId = item.AlimentoId,
                                    Cantidad = item.Cantidad,
                                    UnidadMedida = item.UnidadMedida,
                                    Indicaciones = item.Indicaciones,
                                    Orden = item.Orden,
                                };

                                _context.ItemsOpcionesComidas.Add(nuevoItem);

                                foreach (var alternativa in item.Alternativas.OrderBy(a => a.Id))
                                {
                                    _context.AlternativasItemsComidas.Add(
                                        new AlternativaItemComida
                                        {
                                            ItemOpcionComida = nuevoItem,
                                            AlimentoId = alternativa.AlimentoId,
                                            GrupoEquivalenciaId = alternativa.GrupoEquivalenciaId,
                                            Activa = alternativa.Activa,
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

                return nuevaDieta.Id;
            });
        }
        catch (DbUpdateException ex) when (ConcurrenciaDietaPaciente.EsVersionDuplicada(ex))
        {
            _context.ChangeTracker.Clear();

            return ErrorValidacion(
                "Otra operación creó una dieta con esa versión. Intentá nuevamente."
            );
        }

        return await ObtenerPorIdAsync(nutricionistaId, pacienteDestinoId, nuevaDietaId);
    }

    // PROGRAMAR ACTIVACIÓN
    // ==========================================

    public async Task<ResultadoDieta<DietaDetalleDto>> ProgramarActivacionAsync(
     int nutricionistaId,
     int pacienteId,
     int dietaId,
     ProgramarActivacionDietaDto dto
 )
    {
        var estrategia = _context.Database.CreateExecutionStrategy();

        var error = await estrategia.ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();

            await using var transaccion = await ConcurrenciaDietaPaciente.IniciarTransaccionPacienteAsync(
                _context, pacienteId
            );

            var dieta = await _context.Dietas.FirstOrDefaultAsync(d =>
                d.Id == dietaId
                && d.PacienteId == pacienteId
                && d.Paciente.NutricionistaId == nutricionistaId
            );

            if (dieta is null)
            {
                return DietaNoEncontrada();
            }

            if (dieta.Estado != EstadoDieta.Borrador)
            {
                return ErrorValidacion(
                    "Solo se puede programar la activación de una dieta en estado borrador."
                );
            }

            var hoy = ObtenerFechaLocalActual();

            if (!await TieneAlimentosAsync(dietaId))
            {
                return ErrorValidacion(
                    "No se puede programar una dieta sin alimentos activos."
                );
            }

            if (dto.FechaActivacion <= hoy)
            {
                return ErrorValidacion(
                    "La fecha de activación programada debe ser posterior a hoy."
                );
            }

            var existeOtraProgramada = await _context
                .Dietas.AsNoTracking()
                .AnyAsync(d =>
                    d.PacienteId == pacienteId
                    && d.Id != dietaId
                    && d.Estado == EstadoDieta.Borrador
                    && d.FechaActivacionProgramada.HasValue
                );

            if (existeOtraProgramada)
            {
                return ErrorValidacion(
                    "El paciente ya tiene otra dieta con activación programada."
                );
            }

            dieta.FechaActivacionProgramada = dto.FechaActivacion;
            dieta.FechaActualizacion = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            if (transaccion is not null)
            {
                await transaccion.CommitAsync();
            }

            return (ResultadoDieta<DietaDetalleDto>?)null;
        });

        if (error is not null)
        {
            return error;
        }

        return await ObtenerPorIdAsync(
            nutricionistaId,
            pacienteId,
            dietaId
        );
    }

    // ==========================================
    // CANCELAR ACTIVACIÓN PROGRAMADA
    // ==========================================

    public async Task<ResultadoDieta<DietaDetalleDto>> CancelarActivacionProgramadaAsync(
       int nutricionistaId,
       int pacienteId,
       int dietaId
   )
    {
        var estrategia = _context.Database.CreateExecutionStrategy();

        var error = await estrategia.ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();

            await using var transaccion = await ConcurrenciaDietaPaciente.IniciarTransaccionPacienteAsync(
                _context, pacienteId
            );

            var dieta = await _context.Dietas.FirstOrDefaultAsync(d =>
                d.Id == dietaId
                && d.PacienteId == pacienteId
                && d.Paciente.NutricionistaId == nutricionistaId
            );

            if (dieta is null)
            {
                return DietaNoEncontrada();
            }

            if (!dieta.FechaActivacionProgramada.HasValue)
            {
                return ErrorValidacion(
                    "La dieta no tiene una activación programada."
                );
            }

            dieta.FechaActivacionProgramada = null;
            dieta.FechaActualizacion = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            if (transaccion is not null)
            {
                await transaccion.CommitAsync();
            }

            return (ResultadoDieta<DietaDetalleDto>?)null;
        });

        if (error is not null)
        {
            return error;
        }

        return await ObtenerPorIdAsync(
            nutricionistaId,
            pacienteId,
            dietaId
        );
    }

    // ==========================================
    // PROCESAR ACTIVACIONES PROGRAMADAS
    // ==========================================

    public async Task<int> ProcesarActivacionesProgramadasAsync(
     CancellationToken cancellationToken = default
 )
    {
        var hoy = ObtenerFechaLocalActual();

        var pendientes = await _context
            .Dietas.AsNoTracking()
            .Where(d =>
                d.Estado == EstadoDieta.Borrador
                && d.FechaActivacionProgramada.HasValue
                && d.FechaActivacionProgramada.Value <= hoy
            )
            .OrderBy(d => d.FechaActivacionProgramada)
            .ThenBy(d => d.Id)
            .Select(d => new
            {
                d.Id,
                d.PacienteId
            })
            .ToListAsync(cancellationToken);

        var activadas = 0;

        foreach (var pendiente in pendientes)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (
                await ActivarDietaInternamenteAsync(
                    pendiente.PacienteId,
                    pendiente.Id,
                    fechaLimiteProgramada: hoy,
                    cancellationToken: cancellationToken
                )
            )
            {
                activadas++;
            }
        }

        return activadas;
    }

    // ==========================================
    // ACTIVAR
    // ==========================================

    public async Task<ResultadoDieta<DietaDetalleDto>> ActivarAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId
    )
    {
        var estado = await _context
            .Dietas.AsNoTracking()
            .Where(d =>
                d.Id == dietaId
                && d.PacienteId == pacienteId
                && d.Paciente.NutricionistaId == nutricionistaId
            )
            .Select(d => (EstadoDieta?)d.Estado)
            .FirstOrDefaultAsync();

        if (estado is null)
        {
            return DietaNoEncontrada();
        }

        if (estado == EstadoDieta.Archivada)
        {
            return ErrorValidacion("Una dieta archivada no puede volver a activarse.");
        }

        if (estado == EstadoDieta.Activa)
        {
            return ErrorValidacion("La dieta ya se encuentra activa.");
        }
        if (!await TieneAlimentosAsync(dietaId))
        {
            return ErrorValidacion(
                "No se puede activar una dieta sin alimentos activos."
            );
        }

        var activada = await ActivarDietaInternamenteAsync(
            pacienteId,
            dietaId,
            nutricionistaId: nutricionistaId
        );

        if (!activada)
        {
            return ErrorValidacion(
                "La dieta ya no está en borrador o fue procesada por otra solicitud."
            );
        }

        return await ObtenerPorIdAsync(nutricionistaId, pacienteId, dietaId);
    }

    // ==========================================
    // ARCHIVAR
    // ==========================================

    public async Task<ResultadoDieta<DietaDetalleDto>> ArchivarAsync(
     int nutricionistaId,
     int pacienteId,
     int dietaId
 )
    {
        var estrategia = _context.Database.CreateExecutionStrategy();

        var error = await estrategia.ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();

            var pacientePertenece = await _context
                .Pacientes.AsNoTracking()
                .AnyAsync(p =>
                    p.Id == pacienteId
                    && p.NutricionistaId == nutricionistaId
                );

            if (!pacientePertenece)
            {
                return DietaNoEncontrada();
            }

            await using var transaccion = await ConcurrenciaDietaPaciente.IniciarTransaccionPacienteAsync(
                _context, pacienteId
            );

            var dieta = await _context.Dietas.FirstOrDefaultAsync(d =>
                d.Id == dietaId
                && d.PacienteId == pacienteId
                && d.Paciente.NutricionistaId == nutricionistaId
            );

            if (dieta is null)
            {
                return DietaNoEncontrada();
            }

            if (dieta.Estado == EstadoDieta.Archivada)
            {
                return ErrorValidacion(
                    "La dieta ya se encuentra archivada."
                );
            }

            var eraActiva = dieta.Estado == EstadoDieta.Activa;
            var ahora = DateTime.UtcNow;
            dieta.Estado = EstadoDieta.Archivada;
            dieta.FechaActivacionProgramada = null;
            dieta.FechaFin ??= DateOnly.FromDateTime(ahora);
            dieta.FechaActualizacion = ahora;

            await _context.SaveChangesAsync();
            if (eraActiva)
            {
                await VigenciasComplementos.RegistrarPlanActualAsync(_context, pacienteId, _reloj);
            }

            if (transaccion is not null)
            {
                await transaccion.CommitAsync();
            }

            return (ResultadoDieta<DietaDetalleDto>?)null;
        });

        if (error is not null)
        {
            return error;
        }

        return await ObtenerPorIdAsync(
            nutricionistaId,
            pacienteId,
            dietaId
        );
    }

    // ==========================================
    // ELIMINAR
    // ==========================================

    public async Task<ResultadoDieta<bool>> EliminarAsync(
    int nutricionistaId,
    int pacienteId,
    int dietaId
)
    {
        var estrategia = _context.Database.CreateExecutionStrategy();

        return await estrategia.ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();

            await using var transaccion =
                await _context.Database.BeginTransactionAsync();

            var pacientePertenece = await _context
                .Pacientes.AsNoTracking()
                .AnyAsync(p =>
                    p.Id == pacienteId
                    && p.NutricionistaId == nutricionistaId
                );

            if (!pacientePertenece)
            {
                return new ResultadoDieta<bool>
                {
                    Exitoso = false,
                    Error = "Dieta no encontrada.",
                    TipoError = TipoErrorDieta.NoEncontrado,
                };
            }

            await ConcurrenciaDietaPaciente.BloquearPacienteAsync(
                _context,
                pacienteId
            );

            var dieta = await _context.Dietas.FirstOrDefaultAsync(d =>
                d.Id == dietaId
                && d.PacienteId == pacienteId
                && d.Paciente.NutricionistaId == nutricionistaId
            );

            if (dieta is null)
            {
                return new ResultadoDieta<bool>
                {
                    Exitoso = false,
                    Error = "Dieta no encontrada.",
                    TipoError = TipoErrorDieta.NoEncontrado,
                };
            }

            if (dieta.Estado != EstadoDieta.Borrador)
            {
                return new ResultadoDieta<bool>
                {
                    Exitoso = false,

                    Error =
                        "Solo se pueden eliminar dietas en estado borrador.",

                    TipoError = TipoErrorDieta.Validacion,
                };
            }

            // La referencia compuesta impide borrar una comida conservando su fila de planificación.
            var plan = await _context.PlanificacionesNutricionalesDietas.Include(p => p.Comidas)
                .SingleOrDefaultAsync(p => p.DietaId == dieta.Id);
            if (plan is not null) _context.PlanificacionesNutricionalesDietas.Remove(plan);
            _context.Dietas.Remove(dieta);

            await _context.SaveChangesAsync();

            await transaccion.CommitAsync();

            return new ResultadoDieta<bool>
            {
                Exitoso = true,
                Datos = true,
                TipoError = TipoErrorDieta.Ninguno,
            };
        });
    }

    // ==========================================
    // ACTIVACIÓN INTERNA
    // ==========================================

    private async Task ActivarDietaInternamenteAsync(Dieta dieta)
    {
        var dietasActivasAnteriores = await _context
            .Dietas.Where(d =>
                d.PacienteId == dieta.PacienteId
                && d.Id != dieta.Id
                && d.Estado == EstadoDieta.Activa
            )
            .ToListAsync();

        foreach (var anterior in dietasActivasAnteriores)
        {
            anterior.Estado = EstadoDieta.Archivada;
            anterior.FechaFin ??= DateOnly.FromDateTime(DateTime.UtcNow);
            anterior.FechaActualizacion = DateTime.UtcNow;
        }

        dieta.Estado = EstadoDieta.Activa;
        dieta.FechaActivacionProgramada = null;
        dieta.FechaActualizacion = DateTime.UtcNow;

        await _context.SaveChangesAsync();
    }

    // ==========================================
    // FECHA LOCAL DE NEGOCIO
    // ==========================================

    private static DateOnly ObtenerFechaLocalActual()
    {
        TimeZoneInfo zonaHoraria;

        try
        {
            zonaHoraria = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");
        }
        catch (TimeZoneNotFoundException)
        {
            zonaHoraria = TimeZoneInfo.FindSystemTimeZoneById("Argentina Standard Time");
        }

        var fechaLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zonaHoraria);

        return DateOnly.FromDateTime(fechaLocal);
    }

    private async Task<bool> ActivarDietaInternamenteAsync(
    int pacienteId,
    int dietaId,
    DateOnly? fechaLimiteProgramada = null,
    int? nutricionistaId = null,
    CancellationToken cancellationToken = default
)
    {
        var estrategia = _context.Database.CreateExecutionStrategy();

        return await estrategia.ExecuteAsync(
            async token =>
            {
                token.ThrowIfCancellationRequested();

                _context.ChangeTracker.Clear();

                await using var transaccion = await ConcurrenciaDietaPaciente.IniciarTransaccionPacienteAsync(
                    _context, pacienteId, token
                );

                var destino = await _context.Dietas.FirstOrDefaultAsync(
                    d =>
                        d.Id == dietaId
                        && d.PacienteId == pacienteId
                        && d.Estado == EstadoDieta.Borrador
                        && (
                            !nutricionistaId.HasValue
                            || d.Paciente.NutricionistaId
                                == nutricionistaId.Value
                        ),
                    token
                );

                if (destino is null)
                {
                    return false;
                }

                if (!await TieneAlimentosAsync(dietaId, token))
                {
                    return false;
                }

                if (
                    fechaLimiteProgramada.HasValue
                    && (
                        !destino.FechaActivacionProgramada.HasValue
                        || destino.FechaActivacionProgramada.Value
                            > fechaLimiteProgramada.Value
                    )
                )
                {
                    return false;
                }

                var anteriores = await _context
                    .Dietas.Where(d =>
                        d.PacienteId == pacienteId
                        && d.Id != dietaId
                        && d.Estado == EstadoDieta.Activa
                    )
                    .ToListAsync(token);

                var ahora = DateTime.UtcNow;
                var hoy = ObtenerFechaLocalActual();

                foreach (var anterior in anteriores)
                {
                    anterior.Estado = EstadoDieta.Archivada;
                    anterior.FechaFin ??= hoy;
                    anterior.FechaActualizacion = ahora;
                }

                if (anteriores.Count > 0)
                {
                    await _context.SaveChangesAsync(token);
                }

                destino.Estado = EstadoDieta.Activa;
                destino.FechaActivacionProgramada = null;
                destino.FechaActualizacion = ahora;

                await _context.SaveChangesAsync(token);
                await VigenciasComplementos.RegistrarPlanActualAsync(_context, pacienteId, _reloj, token);

                if (transaccion is not null)
                {
                    await transaccion.CommitAsync(token);
                }

                return true;
            },
            cancellationToken
        );
    }

    // ==========================================
    // MAPPER
    // ==========================================

    private static DietaDetalleDto MapearDetalle(Dieta dieta, int cantidadComidas)
    {
        /*
         * Calculamos los nutrientes reales
         * utilizando las opciones predeterminadas
         * de cada sección.
         *
         * Los objetivos nutricionales son
         * independientes de estos totales.
         */

        var secciones =
            dieta.Comidas?.SelectMany(c => c.Secciones).ToList() ?? new List<SeccionComida>();

        var resultadoTotales = CalculadoraTotalesNutricionales.CalcularSecciones(secciones);

        return new DietaDetalleDto
        {
            Id = dieta.Id,

            PacienteId = dieta.PacienteId,

            Nombre = dieta.Nombre,

            Descripcion = dieta.Descripcion,

            Version = dieta.Version,

            Estado = dieta.Estado.ToString(),

            FechaInicio = dieta.FechaInicio,

            FechaFin = dieta.FechaFin,

            FechaActivacionProgramada = dieta.FechaActivacionProgramada,

            ObservacionesGenerales = dieta.ObservacionesGenerales,

            CantidadComidas = cantidadComidas,

            FechaCreacion = dieta.FechaCreacion,

            FechaActualizacion = dieta.FechaActualizacion,

            Totales = MapeadorTotalesNutricionales.Mapear(
            resultadoTotales),

            // OBJETIVOS NUTRICIONALES DIARIOS

            ObjetivoCalorias = dieta.ObjetivoCalorias,

            ObjetivoProteinas = dieta.ObjetivoProteinas,

            ObjetivoCarbohidratos = dieta.ObjetivoCarbohidratos,

            ObjetivoGrasas = dieta.ObjetivoGrasas,
        };
    }

    // ==========================================
    // MAPPER TOTALES
    // ==========================================


    public async Task<
        ResultadoDieta<BalanceNutricionalDiarioDto>
    > ObtenerBalanceNutricionalDiarioAsync(int nutricionistaId, int pacienteId, int dietaId)
    {
        var resultadoDieta = await ObtenerPorIdAsync(nutricionistaId, pacienteId, dietaId);

        if (!resultadoDieta.Exitoso || resultadoDieta.Datos is null)
        {
            return new ResultadoDieta<BalanceNutricionalDiarioDto>
            {
                Exitoso = false,
                Error = resultadoDieta.Error,
                TipoError = resultadoDieta.TipoError,
            };
        }

        var balance = CalculadoraBalanceNutricional.Calcular(resultadoDieta.Datos);

        return new ResultadoDieta<BalanceNutricionalDiarioDto>
        {
            Exitoso = true,
            Datos = balance,
            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    public async Task<
        ResultadoDieta<DistribucionNutricionalDto>
    > ObtenerDistribucionNutricionalAsync(int nutricionistaId, int pacienteId, int dietaId)
    {
        var dieta = await _context
            .Dietas.AsNoTracking()
            .Include(d => d.Comidas)
            .FirstOrDefaultAsync(d =>
                d.Id == dietaId
                && d.PacienteId == pacienteId
                && d.Paciente.NutricionistaId == nutricionistaId
            );

        if (dieta is null)
        {
            return new ResultadoDieta<DistribucionNutricionalDto>
            {
                Exitoso = false,

                Error = "Dieta no encontrada.",

                TipoError = TipoErrorDieta.NoEncontrado,
            };
        }

        var distribucion = CalculadoraDistribucionNutricional.Calcular(dieta);

        return new ResultadoDieta<DistribucionNutricionalDto>
        {
            Exitoso = true,

            Datos = distribucion,

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    public async Task<
        ResultadoDieta<ComparacionAlternativasDietaDto>
    > ObtenerComparacionCaloricaPorSeccionAsync(int nutricionistaId, int pacienteId, int dietaId)
    {
        var dieta = await _context
            .Dietas.AsNoTracking()
            .Include(d => d.Comidas)
                .ThenInclude(c => c.Secciones)
                    .ThenInclude(s => s.Opciones)
                        .ThenInclude(o => o.Items)
                            .ThenInclude(i => i.Alimento)
            .AsSplitQuery()
            .FirstOrDefaultAsync(d =>
                d.Id == dietaId
                && d.PacienteId == pacienteId
                && d.Paciente.NutricionistaId == nutricionistaId
            );

        if (dieta is null)
        {
            return new ResultadoDieta<ComparacionAlternativasDietaDto>
            {
                Exitoso = false,
                Error = "Dieta no encontrada.",
                TipoError = TipoErrorDieta.NoEncontrado,
            };
        }

        var comparacion = CalculadoraComparacionAlternativas.Calcular(dieta);

        return new ResultadoDieta<ComparacionAlternativasDietaDto>
        {
            Exitoso = true,
            Datos = comparacion,
            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    public async Task<
        ResultadoDieta<SimulacionAjustesPorcionesDto>
    > ObtenerSugerenciasAjustePorcionesAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId
    )
    {
        var comida = await _context
            .Comidas.AsNoTracking()
            .Include(c => c.Secciones)
                .ThenInclude(s => s.Opciones.Where(o => o.EsPredeterminada))
                    .ThenInclude(o => o.Items)
                        .ThenInclude(i => i.Alimento)
            .AsSplitQuery()
            .FirstOrDefaultAsync(c =>
                c.Id == comidaId
                && c.DietaId == dietaId
                && c.Dieta.PacienteId == pacienteId
                && c.Dieta.Paciente.NutricionistaId == nutricionistaId
            );

        if (comida is null)
        {
            return new ResultadoDieta<SimulacionAjustesPorcionesDto>
            {
                Exitoso = false,
                Error = "Comida no encontrada.",
                TipoError = TipoErrorDieta.NoEncontrado,
            };
        }

        var simulacion = SimuladorAjustesPorciones.Calcular(comida);

        return new ResultadoDieta<SimulacionAjustesPorcionesDto>
        {
            Exitoso = true,
            Datos = simulacion,
            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    public async Task<
        ResultadoDieta<SimulacionAjustesPorcionesV2Dto>
    > ObtenerSugerenciasAjustePorcionesV2Async(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId,
        PrioridadAjusteNutricional prioridad
    )
    {
        if (!Enum.IsDefined(prioridad))
        {
            return new ResultadoDieta<SimulacionAjustesPorcionesV2Dto>
            {
                Exitoso = false,
                Error = "La prioridad nutricional no es válida.",
                TipoError = TipoErrorDieta.Validacion,
            };
        }

        var comida = await _context
            .Comidas.AsNoTracking()
            .Include(c => c.Secciones)
                .ThenInclude(s => s.Opciones.Where(o => o.EsPredeterminada))
                    .ThenInclude(o => o.Items)
                        .ThenInclude(i => i.Alimento)
            .AsSplitQuery()
            .FirstOrDefaultAsync(c =>
                c.Id == comidaId
                && c.DietaId == dietaId
                && c.Dieta.PacienteId == pacienteId
                && c.Dieta.Paciente.NutricionistaId == nutricionistaId
            );

        if (comida is null)
        {
            return new ResultadoDieta<SimulacionAjustesPorcionesV2Dto>
            {
                Exitoso = false,
                Error = "Comida no encontrada.",
                TipoError = TipoErrorDieta.NoEncontrado,
            };
        }

        var simulacion = SimuladorAjustesPorcionesV2.Calcular(comida, prioridad);

        return new ResultadoDieta<SimulacionAjustesPorcionesV2Dto>
        {
            Exitoso = true,
            Datos = simulacion,
            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    // ==========================================
    // ERRORES
    // ==========================================

    private static ResultadoDieta<DietaDetalleDto> DietaNoEncontrada(
        string mensaje = "Dieta no encontrada."
    )
    {
        return new ResultadoDieta<DietaDetalleDto>
        {
            Exitoso = false,

            Error = mensaje,

            TipoError = TipoErrorDieta.NoEncontrado,
        };
    }

    private async Task<ResultadoDieta<DietaDetalleDto>> ModificarDatosDietaAsync(
    int nutricionistaId,
    int pacienteId,
    int dietaId,
    string mensajeArchivada,
    Func<Dieta, string?> modificar,
    bool protegerObjetivosPlanificados = false
)
    {
        var estrategia = _context.Database.CreateExecutionStrategy();

        var error = await estrategia.ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();

            var pacientePertenece = await _context
                .Pacientes.AsNoTracking()
                .AnyAsync(p =>
                    p.Id == pacienteId
                    && p.NutricionistaId == nutricionistaId
                );

            if (!pacientePertenece)
            {
                return DietaNoEncontrada();
            }

            await using var transaccion = await ConcurrenciaDietaPaciente.IniciarTransaccionPacienteAsync(
                _context, pacienteId
            );

            var dieta = await _context.Dietas.FirstOrDefaultAsync(d =>
                d.Id == dietaId
                && d.PacienteId == pacienteId
                && d.Paciente.NutricionistaId == nutricionistaId
            );

            if (dieta is null)
            {
                return DietaNoEncontrada();
            }

            if (dieta.Estado == EstadoDieta.Archivada)
            {
                return ErrorValidacion(mensajeArchivada);
            }

            var errorValidacion = modificar(dieta);

            if (errorValidacion is not null)
            {
                return ErrorValidacion(errorValidacion);
            }

            if (protegerObjetivosPlanificados)
            {
                var plan = await _context.PlanificacionesNutricionalesDietas.AsNoTracking()
                    .SingleOrDefaultAsync(p => p.DietaId == dieta.Id);
                if (!PlanificacionNutricionalEditor.ObjetivosDiariosCompatibles(plan, PlanificacionNutricionalEditor.Objetivos(dieta)))
                {
                    return new ResultadoDieta<DietaDetalleDto>
                    {
                        Error = PlanificacionNutricionalEditor.ConflictoObjetivos, TipoError = TipoErrorDieta.Conflicto
                    };
                }
            }

            dieta.FechaActualizacion = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            if (dieta.Estado == EstadoDieta.Activa)
            {
                await VigenciasComplementos.RegistrarPlanActualAsync(_context, pacienteId, _reloj);
            }

            if (transaccion is not null)
            {
                await transaccion.CommitAsync();
            }

            return (ResultadoDieta<DietaDetalleDto>?)null;
        });

        if (error is not null)
        {
            return error;
        }

        return await ObtenerPorIdAsync(
            nutricionistaId,
            pacienteId,
            dietaId
        );
    }

    private static ResultadoDieta<DietaDetalleDto> ErrorValidacion(string mensaje)
    {
        return new ResultadoDieta<DietaDetalleDto>
        {
            Exitoso = false,

            Error = mensaje,

            TipoError = TipoErrorDieta.Validacion,
        };
    }

    private async Task<bool> TieneAlimentosAsync(
    int dietaId,
    CancellationToken cancellationToken = default
)
    {
        return await _context.ItemsOpcionesComidas
            .AsNoTracking()
            .AnyAsync(
                i =>
                    i.OpcionSeccionComida
                        .SeccionComida
                        .Comida
                        .DietaId == dietaId
                    && i.Cantidad > 0
                    && i.Alimento.Activo,
                cancellationToken
            );
    }
}
