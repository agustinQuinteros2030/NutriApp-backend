using NutriApp.Enums;
using NutriApp.Enums.Alimentos;

namespace NutriApp.Models.Dietas;

public enum OrigenCapturaNutricional
{
    Original = 1,
    Reconstruida = 2
}

public sealed class DietaAlimentoSnapshot
{
    public int DietaId { get; init; }
    public int AlimentoId { get; init; }
    public required string Nombre { get; init; }
    public decimal CantidadBase { get; init; }
    public UnidadMedida UnidadBase { get; init; }
    public decimal? Calorias { get; init; }
    public decimal? Proteinas { get; init; }
    public decimal? Carbohidratos { get; init; }
    public decimal? Grasas { get; init; }
    public DateTime FechaCapturaUtc { get; init; }
    public OrigenCapturaNutricional OrigenCaptura { get; init; }
    public int VersionEsquema { get; init; }
}

public sealed class DietaAlternativaSnapshot
{
    public int AlternativaItemComidaId { get; init; }
    public int DietaId { get; init; }
    public int AlimentoOrigenId { get; init; }
    public int AlimentoDestinoId { get; init; }
    public int GrupoEquivalenciaId { get; init; }
    public required string NombreGrupo { get; init; }
    public CriterioEquivalencia Criterio { get; init; }
    public DateTime FechaCapturaUtc { get; init; }
    public OrigenCapturaNutricional OrigenCaptura { get; init; }
    public int VersionEsquema { get; init; }
}
