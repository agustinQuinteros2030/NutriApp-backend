namespace NutriApp.Models.PlantillasDietas;

public sealed class PlantillasDietaInicializacion
{
    public int Id { get; set; }

    public int NutricionistaId { get; set; }

    public string VersionPlantillas { get; set; } = string.Empty;

    public DateTime FechaInicializacion { get; set; } = DateTime.UtcNow;
}