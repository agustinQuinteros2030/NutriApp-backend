namespace NutriApp.Models.InteligenciaArtificial;

public enum EstadoOperacionGeneracionIA
{
    Reservada = 1,
    Completada = 2,
    Fallida = 3,
    Incierta = 4
}

public sealed class OperacionGeneracionIA
{
    public Guid Id { get; set; }

    public int NutricionistaId { get; set; }

    public int? PacienteId { get; set; }

    public Guid ClaveIdempotencia { get; set; }

    public string HashSolicitud { get; set; }
        = string.Empty;

    public EstadoOperacionGeneracionIA Estado { get; set; }
        = EstadoOperacionGeneracionIA.Reservada;

    public DateTime FechaCreacionUtc { get; set; }

    public DateTime BloqueoHastaUtc { get; set; }

    public DateTime? FechaFinalizacionUtc { get; set; }

    public int? TokensEntrada { get; set; }

    public int? TokensSalida { get; set; }

    // ==========================================
    // CONFIRMACION DE LA PROPUESTA
    // ==========================================

    public string? HashPropuesta { get; set; }

    public string? HashCatalogo { get; set; }

    public int? DietaConfirmadaId { get; set; }
}