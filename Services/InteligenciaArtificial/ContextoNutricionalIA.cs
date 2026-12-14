using System.Text.Json;
using NutriApp.Enums;

namespace NutriApi.Services.InteligenciaArtificial;

public sealed record AlimentoContextoIA(
    string Referencia,
    int AlimentoId,
    int CategoriaId,
    string Nombre,
    decimal CantidadBase,
    UnidadMedida UnidadBase,
    decimal Calorias,
    decimal Proteinas,
    decimal Carbohidratos,
    decimal Grasas,
    bool EsObligatorio
);

public sealed record ContextoNutricionalIA(
    IReadOnlyList<AlimentoContextoIA> Alimentos
)
{
    public AlimentoContextoIA? ResolverReferencia(
        string referencia
    )
    {
        return Alimentos.FirstOrDefault(a =>
            string.Equals(
                a.Referencia,
                referencia,
                StringComparison.Ordinal
            )
        );
    }

    public string CrearJsonProveedor()
    {
        var alimentos = Alimentos.Select(a => new
        {
            referencia = a.Referencia,
            nombre = a.Nombre,
            cantidadBase = a.CantidadBase,
            unidadBase = a.UnidadBase.ToString(),
            calorias = a.Calorias,
            proteinas = a.Proteinas,
            carbohidratos = a.Carbohidratos,
            grasas = a.Grasas,
            obligatorio = a.EsObligatorio
        });

        return JsonSerializer.Serialize(alimentos);
    }
}

public sealed record ResultadoContextoNutricionalIA(
    ContextoNutricionalIA? Contexto,
    string? Error = null
)
{
    public bool Exitoso =>
        Contexto is not null && Error is null;
}