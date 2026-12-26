using Microsoft.EntityFrameworkCore;
using NutriApi.Calculos;
using NutriApi.DTOs.Dietas;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Dietas;

namespace NutriApi.Services.Dietas;

public class ComidaService : IComidaService
{
    private readonly NutriAppDbContext _context;

    public ComidaService(NutriAppDbContext context)
    {
        _context = context;
    }

    // ==========================================
    // CREAR COMIDA
    // ==========================================

    public async Task<ResultadoDieta<ComidaDetalleDto>> CrearComidaInternaAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        CrearComidaDto dto
    )
    {
        var dieta = await _context.Dietas.FirstOrDefaultAsync(d =>
            d.Id == dietaId
            && d.PacienteId == pacienteId
            && d.Paciente.NutricionistaId == nutricionistaId
        );

        if (dieta is null)
        {
            return Error<ComidaDetalleDto>("Dieta no encontrada.", TipoErrorDieta.NoEncontrado);
        }

        if (dieta.Estado == EstadoDieta.Archivada)
        {
            return Error<ComidaDetalleDto>(
                "No se puede modificar una dieta archivada.",
                TipoErrorDieta.Validacion
            );
        }

        if (!Enum.IsDefined(dto.Tipo))
        {
            return Error<ComidaDetalleDto>(
                "El tipo de comida no es válido.",
                TipoErrorDieta.Validacion
            );
        }

        if (await TieneDistribucionGuardadaAsync(dietaId))
        {
            return Error<ComidaDetalleDto>(PlanificacionNutricionalEditor.ConflictoComidas, TipoErrorDieta.Conflicto);
        }

        var comida = new Comida
        {
            DietaId = dietaId,

            Nombre = dto.Nombre.Trim(),

            Tipo = dto.Tipo,

            Orden = dto.Orden,

            Observaciones = dto.Observaciones?.Trim(),
        };

        _context.Comidas.Add(comida);

        await _context.SaveChangesAsync();

        return new ResultadoDieta<ComidaDetalleDto>
        {
            Exitoso = true,

            Datos = MapearComida(comida, new List<SeccionComidaDto>()),

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    // ==========================================
    // LISTAR COMIDAS
    // ==========================================

    public async Task<ResultadoDieta<List<ComidaListadoDto>>> ObtenerComidasAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId
    )
    {
        var comidas = await ConsultarComidas(nutricionistaId, pacienteId, dietaId)
            .SingleOrDefaultAsync();

        if (comidas is null)
        {
            return Error<List<ComidaListadoDto>>(
                "Dieta no encontrada.",
                TipoErrorDieta.NoEncontrado
            );
        }

        return new ResultadoDieta<List<ComidaListadoDto>>
        {
            Exitoso = true,

            Datos = comidas,

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    internal IQueryable<List<ComidaListadoDto>> ConsultarComidas(
        int nutricionistaId,
        int pacienteId,
        int dietaId
    )
    {
        return _context
            .Dietas.AsNoTracking()
            .Where(d =>
                d.Id == dietaId
                && d.PacienteId == pacienteId
                && d.Paciente.NutricionistaId == nutricionistaId
            )
            .AsSingleQuery()
            .Select(d => d.Comidas
                .OrderBy(c => c.Orden)
                .ThenBy(c => c.Id)
                .Select(c => new ComidaListadoDto
                {
                    Id = c.Id,

                    Nombre = c.Nombre,

                    Tipo = c.Tipo.ToString(),

                    Orden = c.Orden,

                    CantidadSecciones = c.Secciones.Count,
                })
                .ToList());
    }

    // ==========================================
    // DETALLE COMIDA
    // ==========================================

    public Task<ResultadoDieta<ComidaDetalleDto>> ObtenerComidaAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId
    ) =>
        ConcurrenciaDietaPaciente.LeerInstantaneaAsync(_context,
            () => ConsultarComidaAsync(nutricionistaId, pacienteId, dietaId, comidaId));

    private async Task<ResultadoDieta<ComidaDetalleDto>> ConsultarComidaAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId
    )
    {
        var comida = await ConsultarDetalle(nutricionistaId, pacienteId, dietaId, comidaId)
            .FirstOrDefaultAsync();

        if (comida is null)
        {
            return Error<ComidaDetalleDto>("Comida no encontrada.", TipoErrorDieta.NoEncontrado);
        }

        var secciones = comida
            .Secciones.OrderBy(s => s.Orden)
            .ThenBy(s => s.Id)
            .Select(s => MapearSeccion(s))
            .ToList();

        return new ResultadoDieta<ComidaDetalleDto>
        {
            Exitoso = true,

            Datos = await MapearDetalleAsync(nutricionistaId, pacienteId, comida, secciones),

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    internal IQueryable<Comida> ConsultarDetalle(
        int nutricionistaId, int pacienteId, int dietaId, int comidaId
    )
    {
        // CalcularSecciones elige una sola predeterminada por sección, incluso si hay empates.
        var opcionesParaTotales = _context.SeccionesComidas
            .Where(s => s.ComidaId == comidaId)
            .SelectMany(s => s.Opciones.Where(o => o.EsPredeterminada)
                .OrderBy(o => o.Orden).ThenBy(o => o.Id).Take(1))
            .Select(o => o.Id);

        // El detalle cuenta todas las opciones, pero solo necesita los ítems de las elegidas.
        return _context.Comidas.AsNoTracking()
            .Where(c =>
                c.Id == comidaId
                && c.DietaId == dietaId
                && c.Dieta.PacienteId == pacienteId
                && c.Dieta.Paciente.NutricionistaId == nutricionistaId
            )
            .Include(c => c.Secciones)
                .ThenInclude(s => s.Opciones)
                    .ThenInclude(o => o.Items.Where(i => opcionesParaTotales.Contains(i.OpcionSeccionComidaId)))
                        .ThenInclude(i => i.Alimento)
            .AsSplitQuery();
    }

    // ==========================================
    // EDITAR COMIDA
    // ==========================================

    public async Task<ResultadoDieta<ComidaDetalleDto>> EditarComidaInternaAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId,
        EditarComidaDto dto
    )
    {
        var comida = await _context
            .Comidas.Include(c => c.Dieta)
            .Include(c => c.Secciones)
                .ThenInclude(s => s.Opciones)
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
            return Error<ComidaDetalleDto>("Comida no encontrada.", TipoErrorDieta.NoEncontrado);
        }

        if (comida.Dieta.Estado == EstadoDieta.Archivada)
        {
            return Error<ComidaDetalleDto>(
                "No se puede modificar una dieta archivada.",
                TipoErrorDieta.Validacion
            );
        }

        if (!Enum.IsDefined(dto.Tipo))
        {
            return Error<ComidaDetalleDto>(
                "El tipo de comida no es válido.",
                TipoErrorDieta.Validacion
            );
        }

        comida.Nombre = dto.Nombre.Trim();

        comida.Tipo = dto.Tipo;

        comida.Orden = dto.Orden;

        comida.Observaciones = dto.Observaciones?.Trim();

        await _context.SaveChangesAsync();

        var secciones = comida
            .Secciones.OrderBy(s => s.Orden)
            .ThenBy(s => s.Id)
            .Select(s => MapearSeccion(s))
            .ToList();

        return new ResultadoDieta<ComidaDetalleDto>
        {
            Exitoso = true,

            Datos = await MapearDetalleAsync(nutricionistaId, pacienteId, comida, secciones),

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    // ==========================================
    // ELIMINAR COMIDA
    // ==========================================

    public async Task<ResultadoDieta<bool>> EliminarComidaInternaAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId
    )
    {
        var comida = await _context
            .Comidas.Include(c => c.Dieta)
            .FirstOrDefaultAsync(c =>
                c.Id == comidaId
                && c.DietaId == dietaId
                && c.Dieta.PacienteId == pacienteId
                && c.Dieta.Paciente.NutricionistaId == nutricionistaId
            );

        if (comida is null)
        {
            return Error<bool>("Comida no encontrada.", TipoErrorDieta.NoEncontrado);
        }

        if (comida.Dieta.Estado == EstadoDieta.Archivada)
        {
            return Error<bool>(
                "No se puede modificar una dieta archivada.",
                TipoErrorDieta.Validacion
            );
        }

        if (await TieneDistribucionGuardadaAsync(dietaId))
        {
            return Error<bool>(PlanificacionNutricionalEditor.ConflictoComidas, TipoErrorDieta.Conflicto);
        }

        if (await ContenidoDietaActiva.QuedariaVaciaAsync(
            _context, nutricionistaId, comida.Dieta, i => i.OpcionSeccionComida.SeccionComida.ComidaId != comidaId))
        {
            return Error<bool>(ContenidoDietaActiva.Mensaje, TipoErrorDieta.Validacion);
        }

        _context.Comidas.Remove(comida);

        await _context.SaveChangesAsync();

        return new ResultadoDieta<bool>
        {
            Exitoso = true,

            Datos = true,

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    // ==========================================
    // CREAR SECCIÓN
    // ==========================================

    public async Task<ResultadoDieta<SeccionComidaDto>> CrearSeccionInternaAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId,
        CrearSeccionComidaDto dto
    )
    {
        var comida = await _context
            .Comidas.Include(c => c.Dieta)
            .FirstOrDefaultAsync(c =>
                c.Id == comidaId
                && c.DietaId == dietaId
                && c.Dieta.PacienteId == pacienteId
                && c.Dieta.Paciente.NutricionistaId == nutricionistaId
            );

        if (comida is null)
        {
            return Error<SeccionComidaDto>("Comida no encontrada.", TipoErrorDieta.NoEncontrado);
        }

        if (comida.Dieta.Estado == EstadoDieta.Archivada)
        {
            return Error<SeccionComidaDto>(
                "No se puede modificar una dieta archivada.",
                TipoErrorDieta.Validacion
            );
        }

        if (!Enum.IsDefined(dto.Tipo))
        {
            return Error<SeccionComidaDto>(
                "El tipo de sección no es válido.",
                TipoErrorDieta.Validacion
            );
        }

        var seccion = new SeccionComida
        {
            ComidaId = comidaId,

            Nombre = dto.Nombre.Trim(),

            Tipo = dto.Tipo,

            Orden = dto.Orden,

            Observaciones = dto.Observaciones?.Trim(),
        };

        _context.SeccionesComidas.Add(seccion);

        await _context.SaveChangesAsync();

        return new ResultadoDieta<SeccionComidaDto>
        {
            Exitoso = true,

            Datos = MapearSeccion(seccion),

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    // ==========================================
    // LISTAR SECCIONES
    // ==========================================

    public async Task<ResultadoDieta<List<SeccionComidaDto>>> ObtenerSeccionesAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId
    )
    {
        var secciones = await ConsultarSecciones(nutricionistaId, pacienteId, dietaId, comidaId)
            .SingleOrDefaultAsync();

        if (secciones is null)
        {
            return Error<List<SeccionComidaDto>>(
                "Comida no encontrada.",
                TipoErrorDieta.NoEncontrado
            );
        }

        return new ResultadoDieta<List<SeccionComidaDto>>
        {
            Exitoso = true,

            Datos = secciones,

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    internal IQueryable<List<SeccionComidaDto>> ConsultarSecciones(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId
    )
    {
        return _context
            .Comidas.AsNoTracking()
            .Where(c =>
                c.Id == comidaId
                && c.DietaId == dietaId
                && c.Dieta.PacienteId == pacienteId
                && c.Dieta.Paciente.NutricionistaId == nutricionistaId
            )
            .AsSingleQuery()
            .Select(c => c.Secciones
                .OrderBy(s => s.Orden)
                .ThenBy(s => s.Id)
                .Select(s => new SeccionComidaDto
                {
                    Id = s.Id,

                    Nombre = s.Nombre,

                    Tipo = s.Tipo.ToString(),

                    Orden = s.Orden,

                    Observaciones = s.Observaciones,

                    CantidadOpciones = s.Opciones.Count,
                })
                .ToList());
    }

    // ==========================================
    // EDITAR SECCIÓN
    // ==========================================

    public async Task<ResultadoDieta<SeccionComidaDto>> EditarSeccionInternaAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId,
        int seccionId,
        EditarSeccionComidaDto dto
    )
    {
        var seccion = await _context
            .SeccionesComidas.Include(s => s.Comida)
                .ThenInclude(c => c.Dieta)
            .Include(s => s.Opciones)
            .FirstOrDefaultAsync(s =>
                s.Id == seccionId
                && s.ComidaId == comidaId
                && s.Comida.DietaId == dietaId
                && s.Comida.Dieta.PacienteId == pacienteId
                && s.Comida.Dieta.Paciente.NutricionistaId == nutricionistaId
            );

        if (seccion is null)
        {
            return Error<SeccionComidaDto>("Sección no encontrada.", TipoErrorDieta.NoEncontrado);
        }

        if (seccion.Comida.Dieta.Estado == EstadoDieta.Archivada)
        {
            return Error<SeccionComidaDto>(
                "No se puede modificar una dieta archivada.",
                TipoErrorDieta.Validacion
            );
        }

        if (!Enum.IsDefined(dto.Tipo))
        {
            return Error<SeccionComidaDto>(
                "El tipo de sección no es válido.",
                TipoErrorDieta.Validacion
            );
        }

        seccion.Nombre = dto.Nombre.Trim();

        seccion.Tipo = dto.Tipo;

        seccion.Orden = dto.Orden;

        seccion.Observaciones = dto.Observaciones?.Trim();

        await _context.SaveChangesAsync();

        return new ResultadoDieta<SeccionComidaDto>
        {
            Exitoso = true,

            Datos = MapearSeccion(seccion),

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    // ==========================================
    // MAPPERS
    // ==========================================

    private async Task<ComidaDetalleDto> MapearDetalleAsync(
        int nutricionistaId, int pacienteId, Comida comida, List<SeccionComidaDto> secciones)
    {
        var captura = await new SnapshotNutricionalDietaService(_context, TimeProvider.System)
            .ObtenerAsync(nutricionistaId, pacienteId, comida.DietaId);
        if (captura is null) return MapearComida(comida, secciones);
        var items = comida.Secciones.SelectMany(s => s.Opciones).SelectMany(o => o.Items);
        return captura.Proyectar(items, () => MapearComida(comida, secciones));
    }

    private static ComidaDetalleDto MapearComida(
    Comida comida,
    List<SeccionComidaDto> secciones
)
    {
        var resultadoTotales =
            CalculadoraTotalesNutricionales.CalcularSecciones(
                comida.Secciones
            );

        return new ComidaDetalleDto
        {
            Id = comida.Id,

            DietaId = comida.DietaId,

            Nombre = comida.Nombre,

            Tipo = comida.Tipo.ToString(),

            Orden = comida.Orden,

            Observaciones = comida.Observaciones,

            Secciones = secciones,

            Totales = MapeadorTotalesNutricionales.Mapear(
                resultadoTotales
            ),

            ObjetivoCalorias = comida.ObjetivoCalorias,

            ObjetivoProteinas = comida.ObjetivoProteinas,

            ObjetivoCarbohidratos = comida.ObjetivoCarbohidratos,

            ObjetivoGrasas = comida.ObjetivoGrasas,
        };
    }

    private static SeccionComidaDto MapearSeccion(SeccionComida seccion)
    {
        return new SeccionComidaDto
        {
            Id = seccion.Id,

            Nombre = seccion.Nombre,

            Tipo = seccion.Tipo.ToString(),

            Orden = seccion.Orden,

            Observaciones = seccion.Observaciones,

            CantidadOpciones = seccion.Opciones?.Count ?? 0,
        };
    }

   

    // ==========================================
    // ELIMINAR SECCIÓN
    // ==========================================

    public async Task<ResultadoDieta<bool>> EliminarSeccionInternaAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId,
        int seccionId
    )
    {
        var seccion = await _context
            .SeccionesComidas.Include(s => s.Comida)
                .ThenInclude(c => c.Dieta)
            .FirstOrDefaultAsync(s =>
                s.Id == seccionId
                && s.ComidaId == comidaId
                && s.Comida.DietaId == dietaId
                && s.Comida.Dieta.PacienteId == pacienteId
                && s.Comida.Dieta.Paciente.NutricionistaId == nutricionistaId
            );

        if (seccion is null)
        {
            return Error<bool>("Sección no encontrada.", TipoErrorDieta.NoEncontrado);
        }

        if (seccion.Comida.Dieta.Estado == EstadoDieta.Archivada)
        {
            return Error<bool>(
                "No se puede modificar una dieta archivada.",
                TipoErrorDieta.Validacion
            );
        }

        if (await ContenidoDietaActiva.QuedariaVaciaAsync(
            _context, nutricionistaId, seccion.Comida.Dieta, i => i.OpcionSeccionComida.SeccionComidaId != seccionId))
        {
            return Error<bool>(ContenidoDietaActiva.Mensaje, TipoErrorDieta.Validacion);
        }

        _context.SeccionesComidas.Remove(seccion);

        await _context.SaveChangesAsync();

        return new ResultadoDieta<bool>
        {
            Exitoso = true,

            Datos = true,

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    private async Task<ResultadoDieta<ComidaDetalleDto>>
    ActualizarObjetivosNutricionalesInternoAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId,
        ActualizarObjetivosNutricionalesDto dto
    )
    {
        var comida = await _context
            .Comidas.Include(c => c.Dieta)
            .FirstOrDefaultAsync(c =>
                c.Id == comidaId
                && c.DietaId == dietaId
                && c.Dieta.PacienteId == pacienteId
                && c.Dieta.Paciente.NutricionistaId == nutricionistaId
            );

        if (comida is null)
        {
            return Error<ComidaDetalleDto>(
                "Comida no encontrada.",
                TipoErrorDieta.NoEncontrado
            );
        }

        if (comida.Dieta.Estado == EstadoDieta.Archivada)
        {
            return Error<ComidaDetalleDto>(
                "No se pueden modificar los objetivos de una dieta archivada.",
                TipoErrorDieta.Validacion
            );
        }

        if (ValidacionEdicionDieta.Objetivos(dto) is { } errorObjetivos)
            return Error<ComidaDetalleDto>(errorObjetivos, TipoErrorDieta.Validacion);

        var plan = await _context.PlanificacionesNutricionalesComidas.AsNoTracking()
            .SingleOrDefaultAsync(p => p.DietaId == dietaId && p.ComidaId == comidaId);
        if (!PlanificacionNutricionalEditor.ObjetivosComidaCompatibles(plan,
            new(dto.ObjetivoCalorias, dto.ObjetivoProteinas, dto.ObjetivoCarbohidratos, dto.ObjetivoGrasas)))
        {
            return Error<ComidaDetalleDto>(PlanificacionNutricionalEditor.ConflictoObjetivos, TipoErrorDieta.Conflicto);
        }

        comida.ObjetivoCalorias = dto.ObjetivoCalorias;
        comida.ObjetivoProteinas = dto.ObjetivoProteinas;
        comida.ObjetivoCarbohidratos = dto.ObjetivoCarbohidratos;
        comida.ObjetivoGrasas = dto.ObjetivoGrasas;

        await _context.SaveChangesAsync();

        return await ObtenerComidaAsync(
            nutricionistaId,
            pacienteId,
            dietaId,
            comidaId
        );
    }

    private Task<bool> TieneDistribucionGuardadaAsync(int dietaId) => _context.PlanificacionesNutricionalesDietas.AsNoTracking()
        .AnyAsync(p => p.DietaId == dietaId && p.TieneDistribucion);

    // ==========================================
    // ERROR GENÉRICO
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

    public Task<ResultadoDieta<ComidaDetalleDto>> CrearComidaAsync(
    int nutricionistaId,
    int pacienteId,
    int dietaId,
    CrearComidaDto dto
)
    {
        return ConcurrenciaDietaPaciente.EjecutarModificacionAsync(
            _context,
            nutricionistaId,
            pacienteId,
            "Dieta no encontrada.",
            () => CrearComidaInternaAsync(
                nutricionistaId,
                pacienteId,
                dietaId,
                dto
            )
        );
    }

    public Task<ResultadoDieta<ComidaDetalleDto>> EditarComidaAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId,
        EditarComidaDto dto
    )
    {
        return ConcurrenciaDietaPaciente.EjecutarModificacionAsync(
            _context,
            nutricionistaId,
            pacienteId,
            "Comida no encontrada.",
            () => EditarComidaInternaAsync(
                nutricionistaId,
                pacienteId,
                dietaId,
                comidaId,
                dto
            )
        );
    }

    public Task<ResultadoDieta<bool>> EliminarComidaAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId
    )
    {
        return ConcurrenciaDietaPaciente.EjecutarCambioContenidoAsync(
            _context,
            nutricionistaId,
            pacienteId,
            dietaId,
            "Comida no encontrada.",
            _ => EliminarComidaInternaAsync(
                nutricionistaId,
                pacienteId,
                dietaId,
                comidaId
            )
        );
    }

    public Task<ResultadoDieta<SeccionComidaDto>> CrearSeccionAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId,
        CrearSeccionComidaDto dto
    )
    {
        return ConcurrenciaDietaPaciente.EjecutarModificacionAsync(
            _context,
            nutricionistaId,
            pacienteId,
            "Comida no encontrada.",
            () => CrearSeccionInternaAsync(
                nutricionistaId,
                pacienteId,
                dietaId,
                comidaId,
                dto
            )
        );
    }

    public Task<ResultadoDieta<SeccionComidaDto>> EditarSeccionAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId,
        int seccionId,
        EditarSeccionComidaDto dto
    )
    {
        return ConcurrenciaDietaPaciente.EjecutarModificacionAsync(
            _context,
            nutricionistaId,
            pacienteId,
            "Sección no encontrada.",
            () => EditarSeccionInternaAsync(
                nutricionistaId,
                pacienteId,
                dietaId,
                comidaId,
                seccionId,
                dto
            )
        );
    }

    public Task<ResultadoDieta<bool>> EliminarSeccionAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId,
        int seccionId
    )
    {
        return ConcurrenciaDietaPaciente.EjecutarCambioContenidoAsync(
            _context,
            nutricionistaId,
            pacienteId,
            dietaId,
            "Sección no encontrada.",
            _ => EliminarSeccionInternaAsync(
                nutricionistaId,
                pacienteId,
                dietaId,
                comidaId,
                seccionId
            )
        );
    }

    public Task<ResultadoDieta<ComidaDetalleDto>>
     ActualizarObjetivosNutricionalesAsync(
         int nutricionistaId,
         int pacienteId,
         int dietaId,
         int comidaId,
         ActualizarObjetivosNutricionalesDto dto
     )
    {
        return ConcurrenciaDietaPaciente.EjecutarModificacionAsync(
            _context,
            nutricionistaId,
            pacienteId,
            "Comida no encontrada.",
            () => ActualizarObjetivosNutricionalesInternoAsync(
                nutricionistaId,
                pacienteId,
                dietaId,
                comidaId,
                dto
            )
        );
    }

}
