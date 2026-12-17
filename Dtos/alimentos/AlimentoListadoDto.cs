namespace NutriApi.DTOs.Alimentos;

public class AlimentoListadoDto
{
    public int Id { get; set; }

    public string Nombre { get; set; } = string.Empty;

    public int CategoriaAlimentoId { get; set; }

    public string Categoria { get; set; } = string.Empty;

    public int? GrupoNutricionalId { get; set; }

    public string? GrupoNutricional { get; set; }

    public decimal CantidadBase { get; set; }

    public string UnidadBase { get; set; } = string.Empty;

    public decimal? Calorias { get; set; }

    public decimal? Proteinas { get; set; }

    public decimal? Carbohidratos { get; set; }

    public decimal? Grasas { get; set; }

    public bool Activo { get; set; }
}
