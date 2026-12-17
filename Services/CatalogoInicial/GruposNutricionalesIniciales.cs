namespace NutriApi.Services.CatalogoInicial;

internal static class GruposNutricionalesIniciales
{
    private const string Proteinas = "PROTEINAS";
    private const string Carbohidratos = "CARBOHIDRATOS";
    private const string GrasasNaturales = "GRASAS_NATURALES";
    private const string Verduras = "VERDURAS";
    private const string Frutas = "FRUTAS";

    internal static IReadOnlyList<(string Codigo, string Nombre)> Definiciones { get; } =
    [
        (Proteinas, "Proteínas"),
        (Carbohidratos, "Carbohidratos"),
        (GrasasNaturales, "Grasas naturales"),
        (Verduras, "Verduras"),
        (Frutas, "Frutas"),
        ("OTROS", "Otros")
    ];

    // Los códigos del catálogo describen el alimento. Su composición se conserva tal como se importó.
    internal static string? Clasificar(CatalogoInicialProvider.AlimentoInicial alimento) =>
        alimento.CategoriaCodigo switch
        {
            "FRUTAS_CRUDAS" => Frutas,
            "VERDURAS_CRUDAS" when alimento.Codigo != "VERDURAS_CRUDAS__VEGETALES_ALMIDONADOS" => Verduras,
            "FRUTOS_SECOS" or "SEMILLAS" => GrasasNaturales,
            "PSEUDOCEREALES_CRUDOS" => Carbohidratos,
            "ARROZ_Y_PASTAS_CRUDOS" when alimento.Codigo != "ARROZ_Y_PASTAS_CRUDOS__FIDEO_DE_LEGUMBRES" => Carbohidratos,
            "SUPLEMENTOS_PROTEICOS_CLINICOS" => Proteinas,
            _ => alimento.Codigo switch
            {
                "CARNE_VACUNA__CORTES_MAGROS" or
                "CARNE_DE_POLLO__CORTES_MAGROS" or
                "CARNE_DE_CERDO__CORTES_MAGROS" or
                "PESCADOS__CORTES_MAGROS_BLANCOS" or
                "ENLATADOS_ESCURRIDOS__ATUN_AL_NATURAL" or
                "HUEVO_Y_PALTA__CLARA_DE_HUEVO" => Proteinas,
                "ACEITES_GRASAS_Y_DULCES__ACEITE_GIRASOL_MAIZ_OLIVA" or
                "ACEITES_GRASAS_Y_DULCES__PASTA_DE_MANI_NATURAL_100" or
                "HUEVO_Y_PALTA__PALTA_HASS_TORRES" => GrasasNaturales,
                _ => null
            }
        };
}
