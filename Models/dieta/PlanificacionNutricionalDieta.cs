namespace NutriApp.Models.Dietas;

public sealed class PlanificacionNutricionalDieta
{
    public int DietaId { get; set; }
    public Dieta Dieta { get; set; } = null!;
    public DateTime FechaCreacionUtc { get; set; }
    public DateTime FechaActualizacionUtc { get; set; }
    public int VersionEsquema { get; set; }
    public Guid Revision { get; set; }
    public bool TieneDistribucion { get; set; }
    public string ContenidoJson { get; set; } = null!;
    public ICollection<PlanificacionNutricionalComida> Comidas { get; set; } = [];
}

public sealed class PlanificacionNutricionalComida
{
    public int DietaId { get; set; }
    public int ComidaId { get; set; }
    public PlanificacionNutricionalDieta Planificacion { get; set; } = null!;
    public Comida Comida { get; set; } = null!;
    public string ContenidoJson { get; set; } = null!;
}
