namespace NutriApi.DTOs.PlantillasDietas;

public sealed class PlantillaInicialDto
{
    public required string Version { get; init; }

    public required string Nombre { get; init; }

    public string? Descripcion { get; init; }

    public required PlantillaInicialContenidoDto Contenido { get; init; }
}

public sealed class PlantillaInicialContenidoDto
{
    public required decimal ObjetivoCalorias { get; init; }

    public string? ObservacionesGenerales { get; init; }

    public required List<PlantillaInicialComidaDto> Comidas { get; init; }
}

public sealed class PlantillaInicialComidaDto
{
    public required string Nombre { get; init; }

    public required int Tipo { get; init; }

    public required int Orden { get; init; }

    public required decimal ObjetivoCalorias { get; init; }

    public required List<PlantillaInicialSeccionDto> Secciones { get; init; }
}

public sealed class PlantillaInicialSeccionDto
{
    public required string Nombre { get; init; }

    public required int Tipo { get; init; }

    public required int Orden { get; init; }

    public required List<PlantillaInicialOpcionDto> Opciones { get; init; }
}

public sealed class PlantillaInicialOpcionDto
{
    public required string Nombre { get; init; }

    public required int Orden { get; init; }

    public required bool EsPredeterminada { get; init; }

    public required List<PlantillaInicialItemDto> Items { get; init; }
}

public sealed class PlantillaInicialItemDto
{
    public required string AlimentoCodigo { get; init; }

    public required decimal Cantidad { get; init; }

    public required int UnidadMedida { get; init; }

    public required int Orden { get; init; }
}