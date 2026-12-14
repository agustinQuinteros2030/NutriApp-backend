namespace NutriApi.DTOs.InteligenciaArtificial;

public sealed class GenerarDietaIADto
{
    public string Nombre { get; set; } = string.Empty;

    public string? Descripcion { get; set; }

    public DateOnly FechaInicio { get; set; }

    public DateOnly? FechaFin { get; set; }

    public decimal ObjetivoCalorias { get; set; }

    public decimal? ObjetivoProteinas { get; set; }

    public decimal? ObjetivoCarbohidratos { get; set; }

    public decimal? ObjetivoGrasas { get; set; }

    public int[] TiposComida { get; set; } = [];

    public int OpcionesPorComida { get; set; } = 2;

    public int[]? AlimentosPermitidosIds { get; set; }

    public int[]? AlimentosObligatoriosIds { get; set; }

    public int[]? AlimentosExcluidosIds { get; set; }

    public bool PreparacionesSencillas { get; set; } = true;
}