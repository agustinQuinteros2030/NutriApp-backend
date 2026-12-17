namespace NutriApp.Models.InteligenciaArtificial;

public enum EstadoOperacionSeguimientoIA
{
    Pendiente = 1,
    Completada = 2,
    Fallida = 3,
    Incierta = 4
}

public sealed class OperacionSeguimientoIA
{
    public Guid Id { get; set; }
    public int NutricionistaId { get; set; }
    public int PacienteId { get; set; }
    public DateOnly InicioSemana { get; set; }
    public DateOnly HastaAnalizado { get; set; }
    public DateOnly DesdeComparacion { get; set; }
    public DateOnly HastaComparacion { get; set; }
    public string HuellaContexto { get; set; } = string.Empty;
    public string VersionPrompt { get; set; } = string.Empty;
    public string Modelo { get; set; } = string.Empty;
    public DateTime FechaReservaUtc { get; set; }
    public DateTime ReservaHastaUtc { get; set; }
    public DateTime? FechaFinalizacionUtc { get; set; }
    public EstadoOperacionSeguimientoIA Estado { get; set; }
    public bool CuentaParaCuota { get; set; }
    public int? VersionSemana { get; set; }
    public string? InformeJson { get; set; }
}
