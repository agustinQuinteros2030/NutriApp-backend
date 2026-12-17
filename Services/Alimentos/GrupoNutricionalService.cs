using Microsoft.EntityFrameworkCore;
using NutriApi.DTOs.Alimentos;
using NutriApi.Services.CatalogoInicial;
using NutriApp.Data;
using NutriApp.Models.Alimentos;

namespace NutriApi.Services.Alimentos;

public sealed class GrupoNutricionalService(NutriAppDbContext context)
{
    public Task<List<GrupoNutricionalDto>> ObtenerTodosAsync(
        int nutricionistaId, bool incluirInactivos, CancellationToken cancellationToken
    ) =>
        GruposPropios(nutricionistaId).AsNoTracking()
            .Where(g => incluirInactivos || g.Activo)
            .OrderBy(g => g.Nombre)
            .ThenBy(g => g.Id)
            .Select(g => new GrupoNutricionalDto(g.Id, g.Nombre, g.Activo))
            .ToListAsync(cancellationToken);

    public Task<ResultadoAlimento<GrupoNutricionalDto>> GuardarAsync(
        int nutricionistaId, int? id, GuardarGrupoNutricionalDto dto, CancellationToken cancellationToken
    )
    {
        var nombre = dto.Nombre?.Trim();
        if (string.IsNullOrEmpty(nombre) || nombre.Length > 100)
        {
            return Task.FromResult(Error<GrupoNutricionalDto>(
                TipoErrorAlimento.Validacion, "Ingresá un nombre de hasta 100 caracteres."
            ));
        }

        return ConcurrenciaCatalogo.EjecutarAsync(context, nutricionistaId, async token =>
        {
            var grupos = GruposPropios(nutricionistaId);
            var grupo = id is int grupoId
                ? await grupos.SingleOrDefaultAsync(g => g.Id == grupoId, token)
                : new GrupoNutricional { NutricionistaId = nutricionistaId };

            if (grupo is null)
            {
                return GrupoNoEncontrado<GrupoNutricionalDto>();
            }

            var nombreNormalizado = nombre.ToUpperInvariant();
            if (await grupos.AnyAsync(g => g.Id != grupo.Id && g.NombreNormalizado == nombreNormalizado, token))
            {
                return Error<GrupoNutricionalDto>(
                    TipoErrorAlimento.Validacion, "Ya existe un grupo nutricional con ese nombre."
                );
            }

            grupo.Nombre = nombre;
            grupo.NombreNormalizado = nombreNormalizado;
            if (!id.HasValue)
            {
                context.GruposNutricionales.Add(grupo);
            }

            await context.SaveChangesAsync(token);
            return Exito(new GrupoNutricionalDto(grupo.Id, grupo.Nombre, grupo.Activo));
        }, cancellationToken);
    }

    public Task<ResultadoAlimento<GrupoNutricionalDto>> CambiarEstadoAsync(
        int nutricionistaId, int id, bool activo, CancellationToken cancellationToken
    ) =>
        ConcurrenciaCatalogo.EjecutarAsync(context, nutricionistaId, async token =>
        {
            var grupo = await GruposPropios(nutricionistaId).SingleOrDefaultAsync(g => g.Id == id, token);
            if (grupo is null)
            {
                return GrupoNoEncontrado<GrupoNutricionalDto>();
            }

            grupo.Activo = activo;
            await context.SaveChangesAsync(token);
            return Exito(new GrupoNutricionalDto(grupo.Id, grupo.Nombre, grupo.Activo));
        }, cancellationToken);

    public Task<ResultadoAlimento<AsignacionGrupoNutricionalDto>> AsignarAsync(
        int nutricionistaId, int alimentoId, int? grupoId, CancellationToken cancellationToken
    ) =>
        ConcurrenciaCatalogo.EjecutarAsync(context, nutricionistaId, async token =>
        {
            var alimento = await context.Alimentos.SingleOrDefaultAsync(
                a => a.NutricionistaId == nutricionistaId && a.Id == alimentoId, token
            );
            if (alimento is null)
            {
                return Error<AsignacionGrupoNutricionalDto>(TipoErrorAlimento.NoEncontrado, "Alimento no encontrado.");
            }

            GrupoNutricional? grupo = null;
            if (grupoId is int id)
            {
                grupo = await GruposPropios(nutricionistaId).SingleOrDefaultAsync(g => g.Id == id, token);
                if (grupo is null)
                {
                    return GrupoNoEncontrado<AsignacionGrupoNutricionalDto>();
                }

                if (!grupo.Activo && alimento.GrupoNutricionalId != id)
                {
                    return Error<AsignacionGrupoNutricionalDto>(
                        TipoErrorAlimento.Validacion, "El grupo nutricional está inactivo."
                    );
                }
            }

            if (alimento.GrupoNutricionalId != grupoId)
            {
                alimento.GrupoNutricionalId = grupoId;
                alimento.FechaActualizacion = DateTime.UtcNow;
                await context.SaveChangesAsync(token);
            }

            return Exito(new AsignacionGrupoNutricionalDto(alimento.Id, grupoId, grupo?.Nombre));
        }, cancellationToken);

    private IQueryable<GrupoNutricional> GruposPropios(int nutricionistaId) =>
        context.GruposNutricionales.Where(g => g.NutricionistaId == nutricionistaId);

    private static ResultadoAlimento<T> Exito<T>(T datos) => new() { Exitoso = true, Datos = datos };

    private static ResultadoAlimento<T> GrupoNoEncontrado<T>() =>
        Error<T>(TipoErrorAlimento.NoEncontrado, "Grupo nutricional no encontrado.");

    private static ResultadoAlimento<T> Error<T>(TipoErrorAlimento tipo, string mensaje) =>
        new() { TipoError = tipo, Error = mensaje };
}
