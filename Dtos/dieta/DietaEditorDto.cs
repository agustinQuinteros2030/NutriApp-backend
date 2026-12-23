namespace NutriApi.DTOs.Dietas;

public sealed record DietaEditorDto(
    DietaDetalleDto Dieta,
    string Modo,
    bool Editable,
    IReadOnlyList<IncompatibilidadDietaEditorDto> Incompatibilidades,
    IReadOnlyList<ComidaEditorDto> Comidas,
    HidratacionDietaDto? Hidratacion,
    SuplementacionDietaDto? Suplementacion
)
{
    internal string? ETag { get; init; }
    public PlanificacionNutricionalGuardadaDto? PlanificacionNutricional { get; init; }
}

public sealed record IncompatibilidadDietaEditorDto(int ComidaId, string Codigo);

public sealed record ComidaEditorDto(
    int Id,
    string Tipo,
    string Nombre,
    int Orden,
    string? Observaciones,
    string NombreSeccion,
    string? ObservacionesSeccion,
    decimal? ObjetivoCalorias,
    decimal? ObjetivoProteinas,
    decimal? ObjetivoCarbohidratos,
    decimal? ObjetivoGrasas,
    TotalesNutricionalesDto Totales,
    IReadOnlyList<MenuEditorDto> Menus
);

public sealed record MenuEditorDto(
    int Id,
    string? Nombre,
    int Orden,
    bool EsPredeterminado,
    string? Observaciones,
    TotalesNutricionalesDto Totales,
    IReadOnlyList<ItemMenuEditorDto> Items
);

public sealed record ItemMenuEditorDto(
    int Id,
    int AlimentoId,
    string Nombre,
    decimal Cantidad,
    string UnidadMedida,
    int Orden,
    string? Indicaciones,
    NutricionCalculadaDto? Nutricion,
    IReadOnlyList<AlternativaItemEditorDto> Alternativas
);

public sealed record AlternativaItemEditorDto(
    int Id,
    int AlimentoId,
    int GrupoEquivalenciaId,
    bool Activa
);
