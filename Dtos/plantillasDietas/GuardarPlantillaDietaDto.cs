namespace NutriApi.DTOs.PlantillasDietas;

public class GuardarPlantillaDietaDto
{
    public string Nombre { get; set; } = string.Empty;

    public string? Descripcion { get; set; }

    public PlantillaDietaContenidoDto? Contenido { get; set; }
}