namespace NutriApi.DTOs.Dietas;

public sealed record GuardarDietaEditorDto(
    string? Nombre,
    string? Descripcion,
    DateOnly? FechaInicio,
    DateOnly? FechaFin,
    string? ObservacionesGenerales,
    ObjetivosDietaEditorDto? Objetivos,
    IReadOnlyList<GuardarComidaEditorDto?>? Comidas,
    IReadOnlyList<ConfirmarEliminacionDietaEditorDto?>? EliminacionesConfirmadas
);

public sealed record ObjetivosDietaEditorDto(
    decimal? Calorias, decimal? Proteinas, decimal? Carbohidratos, decimal? Grasas
);

public sealed record GuardarComidaEditorDto(
    int? Id,
    string? Tipo,
    string? Nombre,
    int Orden,
    string? Observaciones,
    ObjetivosDietaEditorDto? Objetivos,
    IReadOnlyList<GuardarMenuEditorDto?>? Menus
);

public sealed record GuardarMenuEditorDto(
    int? Id,
    string? Nombre,
    int Orden,
    bool EsPredeterminado,
    string? Observaciones,
    IReadOnlyList<GuardarItemMenuEditorDto?>? Items
);

public sealed record GuardarItemMenuEditorDto(
    int? Id,
    int AlimentoId,
    decimal Cantidad,
    string? UnidadMedida,
    int Orden,
    string? Indicaciones
);

public sealed record ConfirmarEliminacionDietaEditorDto(string? Tipo, int Id);

public sealed record EliminacionDietaEditorDto(string Tipo, int Id, int CantidadAlternativas);

public sealed record ErrorDietaEditorDto(string Codigo, string Campo, string Mensaje);

public sealed record PrevisualizacionDietaEditorDto(
    TotalesNutricionalesDto Totales,
    IReadOnlyList<ComidaEditorDto> Comidas,
    IReadOnlyList<ErrorDietaEditorDto> Advertencias,
    IReadOnlyList<EliminacionDietaEditorDto> EliminacionesRequeridas
);
