namespace NutriApi.DTOs.Pagos;

public class GuardarCuotaPacienteDto
{
    public string Concepto { get; set; } = "Cuota mensual";

    public DateOnly Periodo { get; set; }

    public decimal Monto { get; set; }

    public DateOnly FechaVencimiento { get; set; }

    public string? Observaciones { get; set; }
}
