using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;

namespace NutriApi;

public sealed class PaginacionOpcional : IValidatableObject
{
    [Range(1, int.MaxValue)]
    public int? Pagina { get; set; }

    [Range(1, 100)]
    public int? TamanoPagina { get; set; }

    internal int Tamano => TamanoPagina ?? 20;
    internal long Desplazamiento => ((Pagina ?? 1) - 1L) * Tamano;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Desplazamiento > int.MaxValue)
            yield return new ValidationResult("La página solicitada es demasiado alta.", [nameof(Pagina)]);
    }
}

internal static class PaginacionConsultas
{
    public static IQueryable<T> Paginar<T>(
        this IOrderedQueryable<T> consulta, PaginacionOpcional? opciones,
        Expression<Func<T, int>>? desempate = null
    )
    {
        if (opciones is null or { Pagina: null, TamanoPagina: null }) return consulta;
        if (desempate is not null) consulta = consulta.ThenBy(desempate);
        return consulta.Skip(checked((int)opciones.Desplazamiento)).Take(opciones.Tamano);
    }
}
