using NutriApp.Models.Usuarios;

namespace NutriApp.Models.Alimentos;

public class GrupoNutricional
{
    public int Id { get; set; }

    public int NutricionistaId { get; set; }

    public string Nombre { get; set; } = string.Empty;

    public string NombreNormalizado { get; set; } = string.Empty;

    public string? CodigoInicial { get; set; }

    public bool Activo { get; set; } = true;

    public Nutricionista Nutricionista { get; set; } = null!;
}
