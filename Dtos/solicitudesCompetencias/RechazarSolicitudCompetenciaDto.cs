using System.ComponentModel.DataAnnotations;

namespace NutriApi.DTOs.SolicitudesCompetencias;

public class RechazarSolicitudCompetenciaDto
{
    [Required]
    [MaxLength(500)]
    public string Motivo { get; set; } = string.Empty;
}
