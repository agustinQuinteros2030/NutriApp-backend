using System.ComponentModel.DataAnnotations;
using NutriApi.DTOs.Dietas;

namespace NutriApi.DTOs.InteligenciaArtificial;

public sealed class ConfirmarDietaIADto
{
    public Guid OperacionId { get; set; }

    [Required]
    public CrearDietaDesdeContenidoDto? Dieta { get; set; }
}