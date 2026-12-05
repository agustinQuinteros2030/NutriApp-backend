namespace NutriApp.Models.Pagos;

public class RecordatorioCuota
{
    public int CuotaPacienteId { get; set; }

    public DateOnly FechaVencimiento { get; set; }

    public string Estado { get; set; } = "Reservado";

    public DateTime FechaReservaUtc { get; set; }

    public DateTime? FechaProcesamientoUtc { get; set; }

    public CuotaPaciente CuotaPaciente { get; set; } = null!;
}