using System.Text.Json.Serialization;
using NutriApi.DTOs.Dietas;

namespace NutriApi.DTOs.InteligenciaArtificial;

public sealed record PropuestaDietaIADto(
    int PacienteId,

    CrearDietaDesdeContenidoDto Dieta,

    EvaluacionNutricionalIADto Evaluacion
)
{
    public bool RequiereRevisionProfesional => true;

    [JsonIgnore]
    internal string? HuellaCatalogo { get; init; }
}