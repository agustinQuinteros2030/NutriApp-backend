using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace NutriApi.DTOs.Alimentos;

public sealed record GrupoNutricionalDto(int Id, string Nombre, bool Activo);

public sealed record GuardarGrupoNutricionalDto([Required, StringLength(100)] string Nombre);

public sealed record AsignacionGrupoNutricionalDto(int AlimentoId, int? GrupoNutricionalId, string? GrupoNutricional);

public sealed class AsignarGrupoNutricionalDto
{
    [JsonRequired]
    [Range(1, int.MaxValue)]
    public int? GrupoNutricionalId { get; init; }
}
