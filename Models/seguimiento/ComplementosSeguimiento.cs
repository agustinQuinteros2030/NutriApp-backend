namespace NutriApp.Models.Seguimiento;

public sealed class VigenciaComplementosPaciente
{
    public long Id { get; set; }
    public int PacienteId { get; set; }
    public DateOnly FechaDesde { get; set; }
    public DateTime FechaCreacionUtc { get; set; }
    public int? DietaId { get; set; }
    public int? VersionDieta { get; set; }
    public DateOnly? InicioPlan { get; set; }
    public DateOnly? FinPlan { get; set; }
    public int? ObjetivoMililitros { get; set; }
    public int? ObjetivoVasos { get; set; }
    public string IndicacionesJson { get; set; } = "[]";
}

public sealed class ComplementosDiaPaciente
{
    public int PacienteId { get; set; }
    public DateOnly Fecha { get; set; }
    public bool HidratacionFijada { get; set; }
    public int? ObjetivoMililitros { get; set; }
    public int? ObjetivoVasos { get; set; }
    public bool ConsumoCeroDeclarado { get; set; }
    public long? VigenciaSuplementacionId { get; set; }
}

public sealed class RegistroHidratacionPaciente
{
    public Guid Id { get; set; }
    public int PacienteId { get; set; }
    public DateOnly Fecha { get; set; }
    public Guid ClaveIdempotencia { get; set; }
    public int MililitrosIniciales { get; set; }
    public int Mililitros { get; set; }
    public DateTime FechaCreacionUtc { get; set; }
    public DateTime? FechaActualizacionUtc { get; set; }
    public DateTime? FechaEliminacionUtc { get; set; }
}

public enum EstadoTomaSuplemento
{
    SinInformar,
    Realizada,
    Omitida
}

public sealed class RegistroTomaSuplementoPaciente
{
    public int PacienteId { get; set; }
    public DateOnly Fecha { get; set; }
    public int ItemSuplementacionId { get; set; }
    public EstadoTomaSuplemento Estado { get; set; }
    public DateTime? FechaEjecucionUtc { get; set; }
    public DateTime FechaCreacionUtc { get; set; }
    public DateTime? FechaActualizacionUtc { get; set; }
}
