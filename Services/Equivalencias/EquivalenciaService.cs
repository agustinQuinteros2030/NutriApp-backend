using Microsoft.EntityFrameworkCore;
using NutriApi.Calculos;
using NutriApi.DTOs.Equivalencias;
using NutriApi.Services.Dietas;
using NutriApi.Utilidades;
using NutriApp.Data;
using NutriApp.Models.Alimentos;

namespace NutriApi.Services.Equivalencias;

public class EquivalenciaService : IEquivalenciaService
{
    private readonly NutriAppDbContext _context;

    public EquivalenciaService(NutriAppDbContext context)
    {
        _context = context;
    }

    // ==========================================
    // CREAR GRUPO
    // ==========================================

    public async Task<ResultadoEquivalencia<GrupoEquivalenciaDetalleDto>> CrearGrupoAsync(
        int nutricionistaId,
        CrearGrupoEquivalenciaDto dto
    )
    {
        var nombre = dto.Nombre.Trim();
        var patronNombre = PatronesBusqueda.Escapar(nombre);

        // ======================================
        // VALIDAR CRITERIO
        // ======================================

        if (!Enum.IsDefined(dto.Criterio))
        {
            return ErrorGrupo(
                "El criterio de equivalencia no es válido.",
                TipoErrorEquivalencia.Validacion
            );
        }

        // ======================================
        // EVITAR NOMBRE DUPLICADO
        // ======================================

        var existe = await _context.GruposEquivalencias.AnyAsync(g =>
            g.NutricionistaId == nutricionistaId && EF.Functions.ILike(g.Nombre, patronNombre, "!")
        );

        static ResultadoEquivalencia<GrupoEquivalenciaDetalleDto> NombreDuplicado() => ErrorGrupo(
            "Ya existe un grupo de equivalencias con ese nombre.",
            TipoErrorEquivalencia.Validacion
        );

        if (existe)
            return NombreDuplicado();

        // ======================================
        // CREAR
        // ======================================

        var grupo = new GrupoEquivalencia
        {
            NutricionistaId = nutricionistaId,

            Nombre = nombre,

            Descripcion = dto.Descripcion?.Trim(),

            Criterio = dto.Criterio,

            Activo = true,

            FechaCreacion = DateTime.UtcNow,
        };

        _context.GruposEquivalencias.Add(grupo);

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException error) when (UnicidadNombreCatalogo.EsDuplicado(error))
        {
            return NombreDuplicado();
        }

        return new ResultadoEquivalencia<GrupoEquivalenciaDetalleDto>
        {
            Exitoso = true,

            TipoError = TipoErrorEquivalencia.Ninguno,

            Datos = MapearGrupo(grupo),
        };
    }

    // ==========================================
    // LISTAR GRUPOS
    // ==========================================

    public async Task<List<GrupoEquivalenciaListadoDto>> ObtenerGruposAsync(
        int nutricionistaId,
        bool incluirInactivos
    )
    {
        var query = _context
            .GruposEquivalencias.AsNoTracking()
            .Where(g => g.NutricionistaId == nutricionistaId);

        if (!incluirInactivos)
        {
            query = query.Where(g => g.Activo);
        }

        return await query
            .OrderBy(g => g.Nombre)
            .Select(g => new GrupoEquivalenciaListadoDto
            {
                Id = g.Id,

                Nombre = g.Nombre,

                Descripcion = g.Descripcion,

                Criterio = g.Criterio,

                Activo = g.Activo,

                CantidadAlimentos = g.Equivalencias.Count(e =>
                    e.Activa && e.Alimento.NutricionistaId == nutricionistaId
                ),
            })
            .ToListAsync();
    }

    // ==========================================
    // DETALLE GRUPO
    // ==========================================

    public async Task<ResultadoEquivalencia<GrupoEquivalenciaDetalleDto>> ObtenerGrupoPorIdAsync(
        int nutricionistaId,
        int grupoId
    )
    {
        var grupo = await _context
            .GruposEquivalencias.AsNoTracking()
            .Include(g => g.Equivalencias)
                .ThenInclude(e => e.Alimento)
            .FirstOrDefaultAsync(g => g.Id == grupoId && g.NutricionistaId == nutricionistaId);

        if (grupo is null)
        {
            return GrupoNoEncontrado();
        }

        return new ResultadoEquivalencia<GrupoEquivalenciaDetalleDto>
        {
            Exitoso = true,

            TipoError = TipoErrorEquivalencia.Ninguno,

            Datos = MapearGrupo(grupo),
        };
    }

    // ==========================================
    // EDITAR GRUPO
    // ==========================================

    public async Task<ResultadoEquivalencia<GrupoEquivalenciaDetalleDto>> EditarGrupoAsync(
        int nutricionistaId,
        int grupoId,
        EditarGrupoEquivalenciaDto dto
    )
    {
        if (!_context.Database.IsRelational())
            return await GuardarEdicionGrupoAsync(nutricionistaId, grupoId, dto);

        return await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var transaccion = await _context.Database.BeginTransactionAsync();
            await ContenidoDietaActiva.BloquearCatalogoAsync(_context, nutricionistaId, exclusivo: true);
            var resultado = await GuardarEdicionGrupoAsync(nutricionistaId, grupoId, dto);
            if (resultado.Exitoso) await transaccion.CommitAsync();
            return resultado;
        });
    }

    private async Task<ResultadoEquivalencia<GrupoEquivalenciaDetalleDto>> GuardarEdicionGrupoAsync(
        int nutricionistaId, int grupoId, EditarGrupoEquivalenciaDto dto)
    {
        var grupo = await _context
            .GruposEquivalencias.Include(g => g.Equivalencias)
                .ThenInclude(e => e.Alimento)
            .FirstOrDefaultAsync(g => g.Id == grupoId && g.NutricionistaId == nutricionistaId);

        if (grupo is null)
        {
            return GrupoNoEncontrado();
        }

        // ======================================
        // VALIDAR CRITERIO
        // ======================================

        if (!Enum.IsDefined(dto.Criterio))
        {
            return ErrorGrupo(
                "El criterio de equivalencia no es válido.",
                TipoErrorEquivalencia.Validacion
            );
        }

        var nombre = dto.Nombre.Trim();
        var patronNombre = PatronesBusqueda.Escapar(nombre);

        // ======================================
        // EVITAR NOMBRE DUPLICADO
        // ======================================

        var existe = await _context.GruposEquivalencias.AnyAsync(g =>
            g.NutricionistaId == nutricionistaId
            && g.Id != grupoId
            && EF.Functions.ILike(g.Nombre, patronNombre, "!")
        );

        static ResultadoEquivalencia<GrupoEquivalenciaDetalleDto> NombreDuplicado() => ErrorGrupo(
            "Ya existe otro grupo con ese nombre.",
            TipoErrorEquivalencia.Validacion
        );

        if (existe)
            return NombreDuplicado();

        if (grupo.Criterio != dto.Criterio)
        {
            // También se conservan las alternativas desactivadas para poder reactivarlas.
            var alimentos = grupo.Equivalencias.ToDictionary(e => e.AlimentoId, e => e.Alimento);
            await foreach (var referencia in ConsultarConversiones(grupo.Id).AsAsyncEnumerable())
            {
                if (referencia.Cantidad <= 0
                    || !alimentos.TryGetValue(referencia.Origen, out var origen)
                    || !alimentos.TryGetValue(referencia.Destino, out var destino)
                    || AlternativaItemComidaService.ValidarConversion(
                        origen, destino, dto.Criterio, referencia.Cantidad) is not null)
                {
                    return ErrorGrupo(
                        "El nuevo criterio no permite calcular una alternativa existente. Conservá el criterio actual o creá otro grupo.",
                        TipoErrorEquivalencia.Validacion);
                }
            }
        }

        // ======================================
        // ACTUALIZAR
        // ======================================

        grupo.Nombre = nombre;

        grupo.Descripcion = dto.Descripcion?.Trim();

        grupo.Criterio = dto.Criterio;

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException error) when (UnicidadNombreCatalogo.EsDuplicado(error))
        {
            return NombreDuplicado();
        }

        return new ResultadoEquivalencia<GrupoEquivalenciaDetalleDto>
        {
            Exitoso = true,

            TipoError = TipoErrorEquivalencia.Ninguno,

            Datos = MapearGrupo(grupo),
        };
    }

    internal sealed record ConversionGrupo(int Origen, int Destino, decimal Cantidad);

    // Para cada par basta comprobar la cantidad menor, que es la más susceptible de redondearse a cero.
    internal IQueryable<ConversionGrupo> ConsultarConversiones(int grupoId) =>
        _context.AlternativasItemsComidas
            .Where(a => a.GrupoEquivalenciaId == grupoId)
            .GroupBy(a => new { Origen = a.ItemOpcionComida.AlimentoId, Destino = a.AlimentoId })
            .Select(g => new ConversionGrupo(g.Key.Origen, g.Key.Destino, g.Min(a => a.ItemOpcionComida.Cantidad)));

    // ==========================================
    // ACTIVAR / DESACTIVAR GRUPO
    // ==========================================

    public async Task<ResultadoEquivalencia<bool>> CambiarEstadoGrupoAsync(
        int nutricionistaId,
        int grupoId,
        bool activo
    )
    {
        var grupo = await _context.GruposEquivalencias.FirstOrDefaultAsync(g =>
            g.Id == grupoId && g.NutricionistaId == nutricionistaId
        );

        if (grupo is null)
        {
            return new ResultadoEquivalencia<bool>
            {
                Exitoso = false,

                Error = "Grupo de equivalencias no encontrado.",

                TipoError = TipoErrorEquivalencia.NoEncontrado,
            };
        }

        grupo.Activo = activo;

        await _context.SaveChangesAsync();

        return new ResultadoEquivalencia<bool>
        {
            Exitoso = true,

            Datos = true,

            TipoError = TipoErrorEquivalencia.Ninguno,
        };
    }

    // ==========================================
    // AGREGAR ALIMENTO AL GRUPO
    // ==========================================

    public async Task<ResultadoEquivalencia<EquivalenciaAlimentoDto>> AgregarAlimentoAsync(
        int nutricionistaId,
        int grupoId,
        AgregarEquivalenciaAlimentoDto dto
    )
    {
        var grupo = await _context.GruposEquivalencias.FirstOrDefaultAsync(g =>
            g.Id == grupoId && g.NutricionistaId == nutricionistaId
        );

        if (grupo is null)
        {
            return ErrorEquivalencia(
                "Grupo de equivalencias no encontrado.",
                TipoErrorEquivalencia.NoEncontrado
            );
        }

        if (!grupo.Activo)
        {
            return ErrorEquivalencia(
                "No se pueden agregar alimentos a un grupo inactivo.",
                TipoErrorEquivalencia.Validacion
            );
        }

        // ======================================
        // ALIMENTO
        // ======================================

        var alimento = await _context.Alimentos.FirstOrDefaultAsync(a =>
            a.Id == dto.AlimentoId && a.NutricionistaId == nutricionistaId
        );

        if (alimento is null)
        {
            return ErrorEquivalencia("Alimento no encontrado.", TipoErrorEquivalencia.Validacion);
        }

        if (!alimento.Activo)
        {
            return ErrorEquivalencia(
                "No se puede agregar un alimento inactivo.",
                TipoErrorEquivalencia.Validacion
            );
        }

        // ======================================
        // BUSCAR EXISTENTE
        // ======================================

        var existente = await _context.EquivalenciasAlimentos.FirstOrDefaultAsync(e =>
            e.GrupoEquivalenciaId == grupoId && e.AlimentoId == dto.AlimentoId
        );

        /*
         * Por ahora mantenemos:
         *
         * CantidadEquivalente
         * UnidadMedida
         *
         * porque todavía existen partes del
         * sistema que utilizan la lógica anterior.
         *
         * Más adelante se eliminarán una vez que
         * AlternativaItemComidaService utilice
         * exclusivamente el cálculo nutricional.
         */

        if (existente is not null)
        {
            if (existente.Activa)
            {
                return ErrorEquivalencia(
                    "El alimento ya pertenece a este grupo.",
                    TipoErrorEquivalencia.Validacion
                );
            }

            existente.Activa = true;

            await _context.SaveChangesAsync();

            return new ResultadoEquivalencia<EquivalenciaAlimentoDto>
            {
                Exitoso = true,

                TipoError = TipoErrorEquivalencia.Ninguno,

                Datos = MapearEquivalencia(existente, alimento.Nombre),
            };
        }

        // ======================================
        // CREAR EQUIVALENCIA
        // ======================================

        var equivalencia = new EquivalenciaAlimento
        {
            GrupoEquivalenciaId = grupoId,

            AlimentoId = alimento.Id,

            Activa = true,
        };

        _context.EquivalenciasAlimentos.Add(equivalencia);

        await _context.SaveChangesAsync();

        return new ResultadoEquivalencia<EquivalenciaAlimentoDto>
        {
            Exitoso = true,

            TipoError = TipoErrorEquivalencia.Ninguno,

            Datos = MapearEquivalencia(equivalencia, alimento.Nombre),
        };
    }

    // ==========================================
    // ACTIVAR / DESACTIVAR EQUIVALENCIA
    // ==========================================

    public async Task<ResultadoEquivalencia<bool>> CambiarEstadoEquivalenciaAsync(
        int nutricionistaId,
        int grupoId,
        int equivalenciaId,
        bool activa
    )
    {
        var equivalencia = await _context
            .EquivalenciasAlimentos.Include(e => e.GrupoEquivalencia)
            .Include(e => e.Alimento)
            .FirstOrDefaultAsync(e =>
                e.Id == equivalenciaId
                && e.GrupoEquivalenciaId == grupoId
                && e.GrupoEquivalencia.NutricionistaId == nutricionistaId
                && e.Alimento.NutricionistaId == nutricionistaId
            );

        if (equivalencia is null)
        {
            return new ResultadoEquivalencia<bool>
            {
                Exitoso = false,

                Error = "Equivalencia no encontrada.",

                TipoError = TipoErrorEquivalencia.NoEncontrado,
            };
        }

        if (activa)
        {
            if (!equivalencia.GrupoEquivalencia.Activo)
            {
                return new ResultadoEquivalencia<bool>
                {
                    Exitoso = false,

                    Error = "No se pueden activar equivalencias de un grupo inactivo.",

                    TipoError = TipoErrorEquivalencia.Validacion,
                };
            }

            if (!equivalencia.Alimento.Activo)
            {
                return new ResultadoEquivalencia<bool>
                {
                    Exitoso = false,

                    Error = "No se puede activar la equivalencia de un alimento inactivo.",

                    TipoError = TipoErrorEquivalencia.Validacion,
                };
            }
        }

        equivalencia.Activa = activa;

        await _context.SaveChangesAsync();

        return new ResultadoEquivalencia<bool>
        {
            Exitoso = true,

            Datos = true,

            TipoError = TipoErrorEquivalencia.Ninguno,
        };
    }

    public async Task<ResultadoEquivalencia<List<ConversionEquivalenciaDto>>> ConvertirAsync(
        int nutricionistaId,
        int grupoId,
        int alimentoOrigenId,
        decimal cantidad
    )
    {
        // ======================================
        // VALIDAR CANTIDAD
        // ======================================

        if (cantidad <= 0)
        {
            return new ResultadoEquivalencia<List<ConversionEquivalenciaDto>>
            {
                Exitoso = false,

                Error = "La cantidad debe ser mayor a cero.",

                TipoError = TipoErrorEquivalencia.Validacion,
            };
        }

        // ======================================
        // OBTENER GRUPO
        // ======================================

        var grupo = await ConsultarGrupoParaConversion(nutricionistaId, grupoId)
            .FirstOrDefaultAsync();

        if (grupo is null)
        {
            return new ResultadoEquivalencia<List<ConversionEquivalenciaDto>>
            {
                Exitoso = false,

                Error = "Grupo de equivalencias no encontrado.",

                TipoError = TipoErrorEquivalencia.NoEncontrado,
            };
        }

        // ======================================
        // VALIDAR GRUPO
        // ======================================

        if (!grupo.Activo)
        {
            return new ResultadoEquivalencia<List<ConversionEquivalenciaDto>>
            {
                Exitoso = false,

                Error = "El grupo de equivalencias está inactivo.",

                TipoError = TipoErrorEquivalencia.Validacion,
            };
        }

        if (!Enum.IsDefined(grupo.Criterio))
        {
            return new ResultadoEquivalencia<List<ConversionEquivalenciaDto>>
            {
                Exitoso = false,

                Error = "El criterio del grupo de equivalencias no es válido.",

                TipoError = TipoErrorEquivalencia.Validacion,
            };
        }

        // ======================================
        // ALIMENTO ORIGEN
        // ======================================

        var origen = grupo.Equivalencias.FirstOrDefault(e => e.AlimentoId == alimentoOrigenId);

        if (origen is null)
        {
            return new ResultadoEquivalencia<List<ConversionEquivalenciaDto>>
            {
                Exitoso = false,

                Error = "El alimento origen no pertenece al grupo.",

                TipoError = TipoErrorEquivalencia.Validacion,
            };
        }

        // ======================================
        // VALIDAR CANTIDAD BASE
        // ======================================

        if (origen.Alimento.CantidadBase <= 0)
        {
            return new ResultadoEquivalencia<List<ConversionEquivalenciaDto>>
            {
                Exitoso = false,

                Error =
                    $"El alimento '{origen.Alimento.Nombre}' no posee una cantidad base válida.",

                TipoError = TipoErrorEquivalencia.Validacion,
            };
        }

        // ======================================
        // VALIDAR NUTRIENTE ORIGEN
        // ======================================

        var valorOrigen = CalculadoraEquivalencias.ObtenerValorCriterio(
            origen.Alimento,
            grupo.Criterio
        );

        if (!valorOrigen.HasValue || valorOrigen.Value <= 0)
        {
            return new ResultadoEquivalencia<List<ConversionEquivalenciaDto>>
            {
                Exitoso = false,

                Error =
                    $"El alimento '{origen.Alimento.Nombre}' no posee un valor válido de {grupo.Criterio}.",

                TipoError = TipoErrorEquivalencia.Validacion,
            };
        }

        // ======================================
        // CONVERSIONES
        // ======================================

        var conversiones = new List<ConversionEquivalenciaDto>();

        foreach (var destino in grupo.Equivalencias.Where(e => e.AlimentoId != alimentoOrigenId))
        {
            // ==================================
            // VALIDAR CANTIDAD BASE DESTINO
            // ==================================

            if (destino.Alimento.CantidadBase <= 0)
            {
                continue;
            }

            // ==================================
            // VALIDAR NUTRIENTE DESTINO
            // ==================================

            var valorDestino = CalculadoraEquivalencias.ObtenerValorCriterio(
                destino.Alimento,
                grupo.Criterio
            );

            if (!valorDestino.HasValue || valorDestino.Value <= 0)
            {
                continue;
            }

            // ==================================
            // CALCULAR AUTOMÁTICAMENTE
            // ==================================

            var cantidadDestino = CalculadoraEquivalencias.CalcularCantidadDestino(
                cantidad,
                origen.Alimento,
                destino.Alimento,
                grupo.Criterio
            );

            conversiones.Add(
                new ConversionEquivalenciaDto
                {
                    AlimentoId = destino.AlimentoId,

                    Alimento = destino.Alimento.Nombre,

                    Cantidad = cantidadDestino,

                    UnidadMedida = destino.Alimento.UnidadBase.ToString(),
                }
            );
        }

        // ======================================
        // RESULTADO
        // ======================================

        return new ResultadoEquivalencia<List<ConversionEquivalenciaDto>>
        {
            Exitoso = true,

            Datos = conversiones.OrderBy(c => c.Alimento).ToList(),

            TipoError = TipoErrorEquivalencia.Ninguno,
        };
    }

    internal IQueryable<GrupoEquivalencia> ConsultarGrupoParaConversion(int nutricionistaId, int grupoId)
    {
        return _context.GruposEquivalencias.AsNoTracking()
            .Where(g => g.Id == grupoId && g.NutricionistaId == nutricionistaId)
            .Include(g => g.Equivalencias.Where(e =>
                e.Activa && e.Alimento.Activo && e.Alimento.NutricionistaId == nutricionistaId
            ))
                .ThenInclude(e => e.Alimento);
    }

    // ==========================================
    // MAPPERS
    // ==========================================

    private static GrupoEquivalenciaDetalleDto MapearGrupo(GrupoEquivalencia grupo)
    {
        return new GrupoEquivalenciaDetalleDto
        {
            Id = grupo.Id,

            Nombre = grupo.Nombre,

            Descripcion = grupo.Descripcion,

            Criterio = grupo.Criterio.ToString(),

            Activo = grupo.Activo,

            FechaCreacion = grupo.FechaCreacion,

            Equivalencias =
                grupo
                    .Equivalencias?.Where(e =>
                        e.Alimento != null && e.Alimento.NutricionistaId == grupo.NutricionistaId
                    )
                    .Select(e => MapearEquivalencia(e, e.Alimento.Nombre))
                    .OrderBy(e => e.Alimento)
                    .ToList()
                ?? new(),
        };
    }

    private static EquivalenciaAlimentoDto MapearEquivalencia(
        EquivalenciaAlimento equivalencia,
        string alimento
    )
    {
        return new EquivalenciaAlimentoDto
        {
            Id = equivalencia.Id,

            AlimentoId = equivalencia.AlimentoId,

            Alimento = alimento,

            Activa = equivalencia.Activa,
        };
    }

    // ==========================================
    // ERRORES
    // ==========================================

    private static ResultadoEquivalencia<GrupoEquivalenciaDetalleDto> GrupoNoEncontrado()
    {
        return ErrorGrupo(
            "Grupo de equivalencias no encontrado.",
            TipoErrorEquivalencia.NoEncontrado
        );
    }

    private static ResultadoEquivalencia<GrupoEquivalenciaDetalleDto> ErrorGrupo(
        string error,
        TipoErrorEquivalencia tipo
    )
    {
        return new ResultadoEquivalencia<GrupoEquivalenciaDetalleDto>
        {
            Exitoso = false,

            Error = error,

            TipoError = tipo,
        };
    }

    private static ResultadoEquivalencia<EquivalenciaAlimentoDto> ErrorEquivalencia(
        string error,
        TipoErrorEquivalencia tipo
    )
    {
        return new ResultadoEquivalencia<EquivalenciaAlimentoDto>
        {
            Exitoso = false,

            Error = error,

            TipoError = tipo,
        };
    }
}
