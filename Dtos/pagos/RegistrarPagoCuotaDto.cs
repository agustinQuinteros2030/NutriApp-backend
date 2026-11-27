namespace NutriApi.DTOs.Pagos;

public class RegistrarPagoCuotaDto
{
    public decimal Monto { get; set; }

    public DateOnly FechaPago { get; set; }

    public string? MetodoPago { get; set; }

    public string? Observaciones { get; set; }
}
