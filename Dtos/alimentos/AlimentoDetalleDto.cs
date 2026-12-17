namespace NutriApi.DTOs.Alimentos;

public class AlimentoDetalleDto : AlimentoListadoDto
{
    public DateTime FechaCreacion { get; set; }

    public DateTime? FechaActualizacion { get; set; }
}
