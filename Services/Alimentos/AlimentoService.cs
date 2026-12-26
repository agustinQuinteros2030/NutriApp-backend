using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.Alimentos;
using NutriApi.Services.Dietas;
using NutriApi.Utilidades;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;

namespace NutriApi.Services.Alimentos;

public class AlimentoService : IAlimentoService
{
    private readonly NutriAppDbContext _context;

    public AlimentoService(NutriAppDbContext context)
    {
        _context = context;
    }

    // =========================================
    // CREAR
    // =========================================

    public async Task<ResultadoAlimento<AlimentoDetalleDto>> CrearAsync(
        int nutricionistaId,
        CrearAlimentoDto dto
    )
    {
        var categoria = await _context.CategoriasAlimentos.FirstOrDefaultAsync(c =>
            c.Id == dto.CategoriaAlimentoId && c.NutricionistaId == nutricionistaId
        );

        if (categoria is null)
        {
            return new ResultadoAlimento<AlimentoDetalleDto>
            {
                Exitoso = false,

                Error = "La categoría seleccionada no existe.",

                TipoError = TipoErrorAlimento.Validacion,
            };
        }

        if (!categoria.Activa)
        {
            return new ResultadoAlimento<AlimentoDetalleDto>
            {
                Exitoso = false,

                Error = "No se pueden agregar alimentos a una categoría inactiva.",

                TipoError = TipoErrorAlimento.Validacion,
            };
        }

        if (ValidarComposicion(dto.CantidadBase, dto.UnidadBase, dto.Calorias, dto.Proteinas,
            dto.Carbohidratos, dto.Grasas) is { } errorComposicion)
            return errorComposicion;

        var nombre = dto.Nombre.Trim();
        var patronNombre = PatronesBusqueda.Escapar(nombre);

        var existe = await _context.Alimentos.AnyAsync(a =>
            a.NutricionistaId == nutricionistaId && EF.Functions.ILike(a.Nombre, patronNombre, "!")
        );

        static ResultadoAlimento<AlimentoDetalleDto> NombreDuplicado() => new ResultadoAlimento<AlimentoDetalleDto>
        {
            Exitoso = false,

            Error = "Ya existe un alimento con ese nombre.",

            TipoError = TipoErrorAlimento.Validacion,
        };

        if (existe)
            return NombreDuplicado();

        var alimento = new Alimento
        {
            NutricionistaId = nutricionistaId,

            CategoriaAlimentoId = dto.CategoriaAlimentoId,

            Nombre = nombre,

            CantidadBase = dto.CantidadBase,

            UnidadBase = dto.UnidadBase,

            Calorias = dto.Calorias,

            Proteinas = dto.Proteinas,

            Carbohidratos = dto.Carbohidratos,

            Grasas = dto.Grasas,

            Activo = true,

            FechaCreacion = DateTime.UtcNow,
        };

        _context.Alimentos.Add(alimento);

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException error) when (UnicidadNombreCatalogo.EsDuplicado(error))
        {
            return NombreDuplicado();
        }

        return new ResultadoAlimento<AlimentoDetalleDto>
        {
            Exitoso = true,

            TipoError = TipoErrorAlimento.Ninguno,

            Datos = MapearDetalle(alimento, categoria.Nombre),
        };
    }

    // =========================================
    // LISTAR / BUSCAR
    // =========================================

    public async Task<List<AlimentoListadoDto>> ObtenerTodosAsync(
        int nutricionistaId,
        string? buscar,
        int? categoriaId,
        bool incluirInactivos,
        int? grupoNutricionalId = null,
        bool? activo = null,
        bool? sinClasificar = null,
        CancellationToken cancellationToken = default
    )
    {
        var query = _context
            .Alimentos.AsNoTracking()
            .Where(a => a.NutricionistaId == nutricionistaId);

        if (activo is bool estado)
        {
            query = query.Where(a => a.Activo == estado);
        }
        else if (!incluirInactivos)
        {
            query = query.Where(a => a.Activo);
        }

        if (categoriaId.HasValue)
        {
            query = query.Where(a => a.CategoriaAlimentoId == categoriaId.Value);
        }

        if (grupoNutricionalId is int grupoId)
        {
            query = query.Where(a => a.GrupoNutricionalId == grupoId);
        }

        if (sinClasificar is bool buscarSinGrupo)
        {
            query = buscarSinGrupo
                ? query.Where(a => a.GrupoNutricionalId == null)
                : query.Where(a => a.GrupoNutricionalId != null);
        }

        if (!string.IsNullOrWhiteSpace(buscar))
        {
            var patron = $"%{buscar.Trim()}%";
            query = _context.Database.IsNpgsql()
                ? query.Where(a => EF.Functions.ILike(a.Nombre, patron))
                : query.Where(a => EF.Functions.Like(a.Nombre.ToUpper(), patron.ToUpperInvariant()));
        }

        return await query
            .OrderBy(a => a.Nombre)
            .ThenBy(a => a.Id)
            .Select(a => new AlimentoListadoDto
            {
                Id = a.Id,

                Nombre = a.Nombre,

                CategoriaAlimentoId = a.CategoriaAlimentoId,

                Categoria = a.Categoria.Nombre,

                GrupoNutricionalId = a.GrupoNutricionalId,

                GrupoNutricional = a.GrupoNutricional == null ? null : a.GrupoNutricional.Nombre,

                CantidadBase = a.CantidadBase,

                UnidadBase = a.UnidadBase.ToString(),

                Calorias = a.Calorias,
                Proteinas = a.Proteinas,
                Carbohidratos = a.Carbohidratos,
                Grasas = a.Grasas,

                Activo = a.Activo,
            })
            .ToListAsync(cancellationToken);
    }

    // =========================================
    // DETALLE
    // =========================================

    public async Task<ResultadoAlimento<AlimentoDetalleDto>> ObtenerPorIdAsync(
        int nutricionistaId,
        int alimentoId
    )
    {
        var alimento = await _context
            .Alimentos.AsNoTracking()
            .Where(a => a.Id == alimentoId && a.NutricionistaId == nutricionistaId)
            .Select(a => new AlimentoDetalleDto
            {
                Id = a.Id,

                Nombre = a.Nombre,

                CategoriaAlimentoId = a.CategoriaAlimentoId,

                Categoria = a.Categoria.Nombre,

                GrupoNutricionalId = a.GrupoNutricionalId,

                GrupoNutricional = a.GrupoNutricional == null ? null : a.GrupoNutricional.Nombre,

                CantidadBase = a.CantidadBase,

                UnidadBase = a.UnidadBase.ToString(),

                Calorias = a.Calorias,

                Proteinas = a.Proteinas,

                Carbohidratos = a.Carbohidratos,

                Grasas = a.Grasas,

                Activo = a.Activo,

                FechaCreacion = a.FechaCreacion,

                FechaActualizacion = a.FechaActualizacion,
            })
            .FirstOrDefaultAsync();

        if (alimento is null)
        {
            return NoEncontrado();
        }

        return new ResultadoAlimento<AlimentoDetalleDto>
        {
            Exitoso = true,

            Datos = alimento,

            TipoError = TipoErrorAlimento.Ninguno,
        };
    }

    // =========================================
    // EDITAR
    // =========================================

    public async Task<ResultadoAlimento<AlimentoDetalleDto>> EditarAsync(
        int nutricionistaId,
        int alimentoId,
        EditarAlimentoDto dto
    )
    {
        if (!_context.Database.IsRelational())
            return await GuardarEdicionAsync(nutricionistaId, alimentoId, dto);

        return await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var transaccion = await _context.Database.BeginTransactionAsync();
            await ContenidoDietaActiva.BloquearCatalogoAsync(_context, nutricionistaId, exclusivo: true);
            var resultado = await GuardarEdicionAsync(nutricionistaId, alimentoId, dto);
            if (resultado.Exitoso) await transaccion.CommitAsync();
            return resultado;
        });
    }

    private async Task<ResultadoAlimento<AlimentoDetalleDto>> GuardarEdicionAsync(
        int nutricionistaId, int alimentoId, EditarAlimentoDto dto)
    {
        var alimento = await _context.Alimentos.Include(a => a.GrupoNutricional)
            .FirstOrDefaultAsync(a => a.Id == alimentoId && a.NutricionistaId == nutricionistaId);

        if (alimento is null)
        {
            return NoEncontrado();
        }

        var categoria = await _context.CategoriasAlimentos.FirstOrDefaultAsync(c =>
            c.Id == dto.CategoriaAlimentoId && c.NutricionistaId == nutricionistaId
        );

        if (categoria is null)
        {
            return new ResultadoAlimento<AlimentoDetalleDto>
            {
                Exitoso = false,

                Error = "La categoría seleccionada no existe.",

                TipoError = TipoErrorAlimento.Validacion,
            };
        }

        if (!categoria.Activa)
        {
            return new ResultadoAlimento<AlimentoDetalleDto>
            {
                Exitoso = false,

                Error = "La categoría seleccionada está inactiva.",

                TipoError = TipoErrorAlimento.Validacion,
            };
        }

        if (ValidarComposicion(dto.CantidadBase, dto.UnidadBase, dto.Calorias, dto.Proteinas,
            dto.Carbohidratos, dto.Grasas) is { } errorComposicion)
            return errorComposicion;

        var nombre = dto.Nombre.Trim();
        var patronNombre = PatronesBusqueda.Escapar(nombre);

        var existeOtro = await _context.Alimentos.AnyAsync(a =>
            a.NutricionistaId == nutricionistaId
            && a.Id != alimentoId
            && EF.Functions.ILike(a.Nombre, patronNombre, "!")
        );

        static ResultadoAlimento<AlimentoDetalleDto> NombreDuplicado() => new ResultadoAlimento<AlimentoDetalleDto>
        {
            Exitoso = false,

            Error = "Ya existe otro alimento con ese nombre.",

            TipoError = TipoErrorAlimento.Validacion,
        };

        if (existeOtro)
            return NombreDuplicado();

        if (alimento.UnidadBase != dto.UnidadBase
            && await _context.ItemsOpcionesComidas.AnyAsync(i =>
                i.AlimentoId == alimentoId && i.UnidadMedida != dto.UnidadBase))
        {
            return new ResultadoAlimento<AlimentoDetalleDto>
            {
                Exitoso = false,
                Error = "Hay dietas que usan este alimento con otra unidad. Para usar la nueva unidad, creá otro alimento.",
                TipoError = TipoErrorAlimento.Validacion,
            };
        }

        alimento.Nombre = nombre;

        alimento.CategoriaAlimentoId = dto.CategoriaAlimentoId;

        alimento.CantidadBase = dto.CantidadBase;

        alimento.UnidadBase = dto.UnidadBase;

        alimento.Calorias = dto.Calorias;

        alimento.Proteinas = dto.Proteinas;

        alimento.Carbohidratos = dto.Carbohidratos;

        alimento.Grasas = dto.Grasas;

        alimento.FechaActualizacion = DateTime.UtcNow;

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException error) when (UnicidadNombreCatalogo.EsDuplicado(error))
        {
            return NombreDuplicado();
        }

        return new ResultadoAlimento<AlimentoDetalleDto>
        {
            Exitoso = true,

            Datos = MapearDetalle(alimento, categoria.Nombre),

            TipoError = TipoErrorAlimento.Ninguno,
        };
    }

    // =========================================
    // ACTIVAR / DESACTIVAR
    // =========================================

    public async Task<ResultadoAlimento<bool>> CambiarEstadoAsync(
        int nutricionistaId,
        int alimentoId,
        bool activo
    )
    {
        if (activo || !_context.Database.IsRelational())
            return await GuardarEstadoAsync(nutricionistaId, alimentoId, activo);

        return await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            _context.ChangeTracker.Clear();
            await using var transaccion = await _context.Database.BeginTransactionAsync();
            await ContenidoDietaActiva.BloquearCatalogoAsync(_context, nutricionistaId, exclusivo: true);
            var resultado = await GuardarEstadoAsync(nutricionistaId, alimentoId, false);
            if (resultado.Exitoso) await transaccion.CommitAsync();
            return resultado;
        });
    }

    private async Task<ResultadoAlimento<bool>> GuardarEstadoAsync(int nutricionistaId, int alimentoId, bool activo)
    {
        var alimento = await _context.Alimentos.FirstOrDefaultAsync(a =>
            a.Id == alimentoId && a.NutricionistaId == nutricionistaId
        );

        if (alimento is null)
        {
            return new ResultadoAlimento<bool>
            {
                Exitoso = false,

                Error = "Alimento no encontrado.",

                TipoError = TipoErrorAlimento.NoEncontrado,
            };
        }

        if (!activo && alimento.Activo
            && await ContenidoDietaActiva.UltimosItemsDelCatalogo(_context, nutricionistaId, alimentoId).AnyAsync())
        {
            return new ResultadoAlimento<bool>
            {
                Exitoso = false,
                Error = ContenidoDietaActiva.Mensaje,
                TipoError = TipoErrorAlimento.Validacion
            };
        }

        alimento.Activo = activo;

        alimento.FechaActualizacion = DateTime.UtcNow;

        await _context.SaveChangesAsync();

        return new ResultadoAlimento<bool>
        {
            Exitoso = true,

            Datos = true,

            TipoError = TipoErrorAlimento.Ninguno,
        };
    }

    // =========================================
    // HELPERS
    // =========================================

    private static ResultadoAlimento<AlimentoDetalleDto>? ValidarComposicion(
        decimal cantidad, UnidadMedida unidad, decimal? calorias, decimal? proteinas,
        decimal? carbohidratos, decimal? grasas)
    {
        string? error = cantidad switch
        {
            < 0.01m or > 999999m => "La cantidad base debe estar entre 0,01 y 999999.",
            _ when decimal.Round(cantidad, 2) != cantidad => "La cantidad base admite hasta dos decimales.",
            _ when !Enum.IsDefined(unidad) => "Seleccioná gramos, mililitros, unidad o porción.",
            _ => null
        };

        error ??= ValidarNutriente(calorias, "Calorías")
            ?? ValidarNutriente(proteinas, "Proteínas")
            ?? ValidarNutriente(carbohidratos, "Carbohidratos")
            ?? ValidarNutriente(grasas, "Grasas");

        return error is null ? null : new ResultadoAlimento<AlimentoDetalleDto>
        {
            Exitoso = false,
            Error = error,
            TipoError = TipoErrorAlimento.Validacion
        };
    }

    private static string? ValidarNutriente(decimal? valor, string nombre)
    {
        if (valor is null) return null;
        if (valor is < 0m or > 999999m)
            return $"{nombre}: ingresá un valor entre 0 y 999999.";

        return decimal.Round(valor.Value, 2) == valor.Value
            ? null
            : $"{nombre}: ingresá un valor con hasta dos decimales.";
    }

    private static AlimentoDetalleDto MapearDetalle(Alimento alimento, string categoria)
    {
        return new AlimentoDetalleDto
        {
            Id = alimento.Id,

            Nombre = alimento.Nombre,

            CategoriaAlimentoId = alimento.CategoriaAlimentoId,

            Categoria = categoria,

            GrupoNutricionalId = alimento.GrupoNutricionalId,

            GrupoNutricional = alimento.GrupoNutricional?.Nombre,

            CantidadBase = alimento.CantidadBase,

            UnidadBase = alimento.UnidadBase.ToString(),

            Calorias = alimento.Calorias,

            Proteinas = alimento.Proteinas,

            Carbohidratos = alimento.Carbohidratos,

            Grasas = alimento.Grasas,

            Activo = alimento.Activo,

            FechaCreacion = alimento.FechaCreacion,

            FechaActualizacion = alimento.FechaActualizacion,
        };
    }

    private static ResultadoAlimento<AlimentoDetalleDto> NoEncontrado()
    {
        return new ResultadoAlimento<AlimentoDetalleDto>
        {
            Exitoso = false,

            Error = "Alimento no encontrado.",

            TipoError = TipoErrorAlimento.NoEncontrado,
        };
    }
}
