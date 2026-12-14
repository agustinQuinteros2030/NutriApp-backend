using NutriApi.DTOs.PlantillasDietas;

namespace NutriApi.DTOs.Dietas;

public sealed class CrearDietaDesdeContenidoDto
{
    public string Nombre { get; set; } = string.Empty;

    public string? Descripcion { get; set; }

    public DateOnly FechaInicio { get; set; }

    public DateOnly? FechaFin { get; set; }

    public PlantillaDietaContenidoDto? Contenido { get; set; }
}