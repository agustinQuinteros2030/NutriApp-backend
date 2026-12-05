namespace NutriApp.Models.Email;

public class ConsumoEmailDiario
{
    public DateOnly FechaUtc { get; set; }

    public int CantidadIntentos { get; set; }

    public DateTime FechaActualizacionUtc { get; set; }
}