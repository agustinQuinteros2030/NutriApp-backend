using NutriApi.DTOs.Dietas;

namespace NutriApi.DTOs.InteligenciaArtificial;

public sealed record EvaluacionMenuIADto(
    int OrdenComida,
    int OrdenSeccion,
    int OrdenMenu,
    bool EsPredeterminado,
    TotalesNutricionalesDto Totales
);

public sealed record RangoNutrienteIADto(
    decimal Minimo,
    decimal Maximo,
    bool? TodasLasCombinacionesDentroDeRango
);

public sealed record RangosNutricionalesIADto(
    RangoNutrienteIADto Calorias,
    RangoNutrienteIADto Proteinas,
    RangoNutrienteIADto Carbohidratos,
    RangoNutrienteIADto Grasas
);

public sealed record EvaluacionNutricionalIADto(
    TotalesNutricionalesDto TotalesPredeterminados,

    BalanceNutricionalDiarioDto Balance,

    IReadOnlyList<EvaluacionMenuIADto> Menus,

    RangosNutricionalesIADto RangosDiarios,

    bool CumpleObjetivosConfigurados,

    bool TodasLasCombinacionesCumplenObjetivosConfigurados,

    IReadOnlyList<string> Advertencias
);