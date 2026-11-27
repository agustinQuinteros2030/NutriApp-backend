namespace NutriApi.DTOs.Pagos;

public class AvisoCobroPacienteDto
{
    public bool MostrarAviso { get; set; }

    public string TipoAviso { get; set; } = "Ninguno";

    public DateOnly FechaCorte { get; set; }

    public int? CuotaId { get; set; }

    public DateOnly? Periodo { get; set; }

    public DateOnly? FechaVencimiento { get; set; }

    public int? DiasParaVencer { get; set; }

    public int? DiasVencido { get; set; }

    public decimal? SaldoPendiente { get; set; }

    public decimal SaldoVencido { get; set; }

    public int CantidadCuotasVencidas { get; set; }
}
