using Microsoft.EntityFrameworkCore;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Dietas;

namespace NutriApi.Services.Dietas;

internal static class ContenidoDietaActiva
{
    internal const string Mensaje =
        "La dieta activa debe conservar al menos un alimento activo con cantidad positiva.";

    private static readonly UnidadMedida[] Unidades = Enum.GetValues<UnidadMedida>();

    internal static IQueryable<ItemOpcionComida> Validos(NutriAppDbContext context) =>
        context.ItemsOpcionesComidas.AsNoTracking().Where(i => i.Cantidad > 0 && i.Alimento.Activo
            && i.Alimento.CantidadBase > 0 && i.UnidadMedida == i.Alimento.UnidadBase
            && Unidades.Contains(i.UnidadMedida));

    // Las dietas comparten el bloqueo. Editar o desactivar alimentos requiere acceso exclusivo.
    internal static Task BloquearCatalogoAsync(NutriAppDbContext context, int nutricionistaId,
        CancellationToken token = default, bool exclusivo = false)
    {
        if (!context.Database.IsRelational()) return Task.CompletedTask;
        if (context.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Se requiere una transacción para proteger el catálogo.");

        const int espacio = 603264;
        return exclusivo
            ? context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock({espacio}, {nutricionistaId})", token)
            : context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock_shared({espacio}, {nutricionistaId})", token);
    }

    internal static async Task<bool> QuedariaVaciaAsync(NutriAppDbContext context, int nutricionistaId,
        Dieta dieta, System.Linq.Expressions.Expression<Func<ItemOpcionComida, bool>> permanece)
    {
        if (dieta.Estado != EstadoDieta.Activa) return false;
        await BloquearCatalogoAsync(context, nutricionistaId);
        return !await Validos(context)
            .Where(i => i.OpcionSeccionComida.SeccionComida.Comida.DietaId == dieta.Id)
            .AnyAsync(permanece);
    }

    internal static IQueryable<ItemOpcionComida> UltimosItemsDelCatalogo(NutriAppDbContext context, int nutricionistaId, int alimentoId)
    {
        var validos = Validos(context);
        return validos.Where(i => i.AlimentoId == alimentoId
            && i.OpcionSeccionComida.SeccionComida.Comida.Dieta.Estado == EstadoDieta.Activa
            && i.OpcionSeccionComida.SeccionComida.Comida.Dieta.Paciente.NutricionistaId == nutricionistaId
            && !validos.Any(otro => otro.AlimentoId != alimentoId
                && otro.OpcionSeccionComida.SeccionComida.Comida.DietaId
                    == i.OpcionSeccionComida.SeccionComida.Comida.DietaId));
    }
}
