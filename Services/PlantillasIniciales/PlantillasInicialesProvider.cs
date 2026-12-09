using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using NutriApi.DTOs.PlantillasDietas;
using NutriApi.Services.CatalogoInicial;
using NutriApp.Enums;

namespace NutriApi.Services.PlantillasIniciales;

public sealed class PlantillasInicialesProvider
{
    public const string Version = "1.0";

    private readonly string _ruta;

    private readonly CatalogoInicialProvider _catalogoProvider;

    private static readonly JsonSerializerOptions OpcionesJson =
        new(JsonSerializerDefaults.Web)
        {
            MaxDepth = 24,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            NumberHandling = JsonNumberHandling.Strict
        };

    private static readonly (string Archivo, decimal Calorias)[] Archivos =
    [
        ("plan-1800.json", 1800m),
        ("plan-2000.json", 2000m),
        ("plan-2500.json", 2500m),
        ("plan-3000.json", 3000m),
        ("plan-vegetariano.json", 2200m)
    ];

    public PlantillasInicialesProvider(
        IHostEnvironment environment,
        CatalogoInicialProvider catalogoProvider
    )
    {
        _ruta = Path.Combine(
            environment.ContentRootPath,
            "DatosIniciales",
            "PlantillasDietasV1"
        );

        _catalogoProvider = catalogoProvider;
    }

    public IReadOnlyList<PlantillaInicialDto> Obtener()
    {
        var catalogo = _catalogoProvider.Obtener();

        var alimentos = catalogo.Alimentos.ToDictionary(
            a => a.Codigo,
            StringComparer.OrdinalIgnoreCase
        );

        var plantillas = new List<PlantillaInicialDto>();

        var nombres = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase
        );

        foreach (var archivo in Archivos)
        {
            var plantilla = LeerJson(archivo.Archivo);

            ValidarPlantilla(
                plantilla,
                archivo.Calorias,
                alimentos
            );

            Exigir(
                nombres.Add(plantilla.Nombre.Trim()),
                "Existen plantillas iniciales con nombres duplicados."
            );

            plantillas.Add(plantilla);
        }

        return plantillas.AsReadOnly();
    }

    private PlantillaInicialDto LeerJson(string archivo)
    {
        var ruta = Path.Combine(_ruta, archivo);

        if (!File.Exists(ruta))
        {
            throw new FileNotFoundException(
                "No se encontró una plantilla inicial.",
                ruta
            );
        }

        var informacion = new FileInfo(ruta);

        Exigir(
            informacion.Length > 0
                && informacion.Length <= 131072,
            $"El tamaño del archivo {archivo} no es válido."
        );

        try
        {
            return JsonSerializer.Deserialize<PlantillaInicialDto>(
                File.ReadAllText(ruta),
                OpcionesJson
            ) ?? throw new InvalidOperationException(
                $"La plantilla {archivo} está vacía."
            );
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException(
                $"El archivo {archivo} contiene un JSON inválido.",
                ex
            );
        }
    }

    private static void ValidarPlantilla(
        PlantillaInicialDto plantilla,
        decimal caloriasEsperadas,
        IReadOnlyDictionary<
            string,
            CatalogoInicialProvider.AlimentoInicial
        > alimentos
    )
    {
        Exigir(
            plantilla.Version == Version,
            "Versión de plantilla inicial no compatible."
        );

        Exigir(
            NombreValido(plantilla.Nombre, 150),
            "Nombre de plantilla inválido."
        );

        Exigir(
            plantilla.Descripcion is null
                || plantilla.Descripcion.Length <= 500,
            "Descripción de plantilla inválida."
        );

        var contenido = plantilla.Contenido;

        Exigir(
            contenido is not null,
            "La plantilla no contiene información nutricional."
        );

        Exigir(
            contenido.ObjetivoCalorias == caloriasEsperadas,
            "El objetivo calórico no coincide con el archivo."
        );

        Exigir(
            contenido.ObservacionesGenerales is null
                || contenido.ObservacionesGenerales.Length <= 3000,
            "Observaciones generales inválidas."
        );

        Exigir(
            contenido.Comidas is not null
                && contenido.Comidas.Count == 4,
            "La plantilla debe contener cuatro comidas."
        );

        var tiposComidas = new HashSet<int>();

        var ordenesComidas = new HashSet<int>();

        foreach (var comida in contenido.Comidas)
        {
            Exigir(
                comida is not null,
                "La plantilla contiene una comida nula."
            );

            Exigir(
                NombreValido(comida.Nombre, 100)
                    && Enum.IsDefined(typeof(TipoComida), comida.Tipo)
                    && OrdenValido(comida.Orden)
                    && tiposComidas.Add(comida.Tipo)
                    && ordenesComidas.Add(comida.Orden)
                    && comida.ObjetivoCalorias > 0,
                "La plantilla contiene una comida inválida."
            );

            Exigir(
                comida.Secciones is not null
                    && comida.Secciones.Count == 1,
                "Cada comida inicial debe contener una sección."
            );

            foreach (var seccion in comida.Secciones)
            {
                Exigir(
                    seccion is not null,
                    "La plantilla contiene una sección nula."
                );

                Exigir(
                    NombreValido(seccion.Nombre, 100)
                        && Enum.IsDefined(
                            typeof(TipoSeccionComida),
                            seccion.Tipo
                        )
                        && OrdenValido(seccion.Orden),
                    "La plantilla contiene una sección inválida."
                );

                Exigir(
                    seccion.Opciones is not null
                        && seccion.Opciones.Count == 2
                        && seccion.Opciones.All(o => o is not null),
                    "Cada sección inicial debe contener dos menús."
                );

                Exigir(
                    seccion.Opciones.Count(o => o.EsPredeterminada) == 1,
                    "Cada sección debe tener un menú predeterminado."
                );

                var ordenesOpciones = new HashSet<int>();

                foreach (var opcion in seccion.Opciones)
                {
                    Exigir(
                        NombreValido(opcion.Nombre, 100)
                            && OrdenValido(opcion.Orden)
                            && ordenesOpciones.Add(opcion.Orden),
                        "La plantilla contiene un menú inválido."
                    );

                    Exigir(
                        opcion.Items is not null
                            && opcion.Items.Count > 0,
                        "El menú no contiene alimentos."
                    );

                    var ordenesItems = new HashSet<int>();

                    foreach (var item in opcion.Items)
                    {
                        Exigir(
                            item is not null,
                            "El menú contiene un alimento nulo."
                        );

                        Exigir(
                            !string.IsNullOrWhiteSpace(item.AlimentoCodigo)
                                && item.Cantidad >= 0.01m
                                && item.Cantidad <= 999999m
                                && decimal.Round(item.Cantidad, 2)
                                    == item.Cantidad
                                && OrdenValido(item.Orden)
                                && ordenesItems.Add(item.Orden),
                            "El menú contiene un alimento inválido."
                        );

                        if (!alimentos.TryGetValue(
                            item.AlimentoCodigo,
                            out var alimento
                        ))
                        {
                            throw new InvalidOperationException(
                                $"Código de alimento inexistente: " +
                                item.AlimentoCodigo
                            );
                        }

                        Exigir(
                            Enum.TryParse<UnidadMedida>(
                                alimento.UnidadBase,
                                out var unidad
                            )
                            && Enum.IsDefined(unidad)
                            && item.UnidadMedida == (int)unidad,
                            $"Unidad incorrecta: {item.AlimentoCodigo}"
                        );
                    }
                }
            }
        }

        Exigir(
            tiposComidas.SetEquals(
                new[]
                {
                    (int)TipoComida.Desayuno,
                    (int)TipoComida.Almuerzo,
                    (int)TipoComida.Merienda,
                    (int)TipoComida.Cena
                }
            ),
            "La distribución de comidas iniciales es incorrecta."
        );

        Exigir(
            contenido.Comidas.Sum(c => c.ObjetivoCalorias)
                == contenido.ObjetivoCalorias,
            "Los objetivos calóricos de las comidas no coinciden."
        );
    }

    private static bool NombreValido(
        string? nombre,
        int longitudMaxima
    )
    {
        return !string.IsNullOrWhiteSpace(nombre)
            && nombre.Length <= longitudMaxima;
    }

    private static bool OrdenValido(int orden)
    {
        return orden is >= 1 and <= 100;
    }

    private static void Exigir(
        [DoesNotReturnIf(false)] bool condicion,
        string mensaje
    )
    {
        if (!condicion)
        {
            throw new InvalidOperationException(mensaje);
        }
    }
}