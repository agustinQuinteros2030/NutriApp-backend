namespace NutriApi.Services.PlantillasIniciales;

public enum EstadoCargaPlantillas
{
    Importadas,
    YaInicializadas,
    CatalogoNoCompatible,
    NutricionistaNoEncontrado
}

public sealed record ResultadoCargaPlantillas(
    EstadoCargaPlantillas Estado,
    string Version,
    int Cantidad,
    string? Mensaje = null
);

public interface IPlantillasInicialesService
{
    Task<ResultadoCargaPlantillas> InicializarAsync(
        int nutricionistaId,
        CancellationToken cancellationToken = default
    );
}