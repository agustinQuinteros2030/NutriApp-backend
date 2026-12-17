using System.Text.Json.Nodes;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using NutriApi.Services.CatalogoInicial;
using NutriApi.Services.PlantillasIniciales;
using NutriApp.Enums;
using Xunit;

namespace NutriApi.Tests.Integracion.Dietas;

[Trait("Categoria", "Integracion")]
public sealed class PlantillasInicialesProviderTests
{
    [Theory]
    [InlineData(1800)]
    [InlineData(2000)]
    [InlineData(2500)]
    [InlineData(3000)]
    [InlineData(2200)]
    public void Obtener_PlantillaValida_MenuDentroDeTolerancia(int objetivo)
    {
        using var archivos = new ArchivosPrueba();
        var catalogo = archivos.CrearCatalogo();
        var provider = archivos.CrearProvider(catalogo);
        var plantillas = provider.Obtener();
        Assert.Equal(5, plantillas.Count);

        var plantilla = Assert.Single(plantillas.Where(p =>
            p.Contenido.ObjetivoCalorias == objetivo));
        var alimentos = catalogo.Obtener().Alimentos.ToDictionary(
            a => a.Codigo, StringComparer.OrdinalIgnoreCase);

        Assert.Equal("1.0", plantilla.Version);
        Assert.Equal(4, plantilla.Contenido.Comidas.Count);
        Assert.Equal((decimal)objetivo,
            plantilla.Contenido.Comidas.Sum(c => c.ObjetivoCalorias));

        decimal totalPredeterminado = 0m;
        foreach (var comida in plantilla.Contenido.Comidas)
        {
            var seccion = Assert.Single(comida.Secciones);
            Assert.Equal((int)TipoSeccionComida.General, seccion.Tipo);
            Assert.Equal(2, seccion.Opciones.Count);
            Assert.Single(seccion.Opciones.Where(o => o.EsPredeterminada));

            foreach (var opcion in seccion.Opciones)
            {
                Assert.NotEmpty(opcion.Items);
                decimal calorias = 0m;
                foreach (var item in opcion.Items)
                {
                    Assert.True(alimentos.TryGetValue(item.AlimentoCodigo, out var alimento));
                    Assert.NotNull(alimento);
                    Assert.True(alimento!.CantidadBase > 0m);
                    Assert.True(alimento.Calorias.HasValue);
                    calorias += alimento.Calorias!.Value * item.Cantidad / alimento.CantidadBase;
                }

                Assert.InRange(calorias,
                    comida.ObjetivoCalorias * 0.98m,
                    comida.ObjetivoCalorias * 1.02m);

                if (opcion.EsPredeterminada)
                    totalPredeterminado += calorias;
            }
        }

        Assert.InRange(totalPredeterminado, objetivo * 0.98m, objetivo * 1.02m);
    }

    [Fact]
    public void Obtener_LlamadasSucesivas_NoCompartenContenidoMutable()
    {
        using var archivos = new ArchivosPrueba();
        var provider = archivos.CrearProvider(archivos.CrearCatalogo());
        var primera = provider.Obtener();
        primera[0].Contenido.Comidas.Clear();

        var segunda = provider.Obtener();
        Assert.Equal(5, segunda.Count);
        Assert.Equal(4, segunda[0].Contenido.Comidas.Count);
        Assert.NotSame(primera[0], segunda[0]);
    }

    [Fact]
    public void Obtener_PlantillaVegetariana_NoIncluyeCategoriasDeCarneOPescado()
    {
        using var archivos = new ArchivosPrueba();
        var provider = archivos.CrearProvider(archivos.CrearCatalogo());
        var plantilla = Assert.Single(provider.Obtener().Where(p =>
            p.Contenido.ObjetivoCalorias == 2200m));

        var codigos = plantilla.Contenido.Comidas
            .SelectMany(c => c.Secciones)
            .SelectMany(s => s.Opciones)
            .SelectMany(o => o.Items)
            .Select(i => i.AlimentoCodigo);

        string[] prefijosExcluidos =
        ["CARNE_VACUNA__", "CARNE_DE_POLLO__", "CARNE_DE_CERDO__",
         "PESCADOS__", "FIAMBRES_MAGROS__", "ENLATADOS_ESCURRIDOS__ATUN_"];

        Assert.DoesNotContain(codigos, codigo => prefijosExcluidos.Any(p =>
            codigo.StartsWith(p, StringComparison.OrdinalIgnoreCase)));
    }

    [Theory]
    [InlineData("JsonInvalido")]
    [InlineData("VersionInvalida")]
    [InlineData("CampoDesconocido")]
    [InlineData("ComidasNulas")]
    [InlineData("CantidadComidasInvalida")]
    [InlineData("DosPredeterminadas")]
    [InlineData("AlimentoInexistente")]
    [InlineData("UnidadIncorrecta")]
    [InlineData("CantidadNegativa")]
    [InlineData("PrecisionInvalida")]
    [InlineData("OrdenDuplicado")]
    [InlineData("SumaObjetivosInvalida")]
    public void Obtener_ArchivoInvalido_RechazaCarga(string escenario)
    {
        using var archivos = new ArchivosPrueba();
        var ruta = archivos.RutaPlantilla1800;

        if (escenario == "JsonInvalido")
        {
            File.WriteAllText(ruta, "{ JSON invalido");
        }
        else
        {
            var raiz = JsonNode.Parse(File.ReadAllText(ruta))!.AsObject();
            var contenido = raiz["contenido"]!.AsObject();
            var comidas = contenido["comidas"]!.AsArray();
            var comida = comidas[0]!.AsObject();
            var secciones = comida["secciones"]!.AsArray();
            var opciones = secciones[0]!["opciones"]!.AsArray();
            var items = opciones[0]!["items"]!.AsArray();
            var item = items[0]!.AsObject();

            switch (escenario)
            {
                case "VersionInvalida":
                    raiz["version"] = "999.0";
                    break;
                case "CampoDesconocido":
                    item["campoDesconocido"] = true;
                    break;
                case "ComidasNulas":
                    contenido["comidas"] = null;
                    break;
                case "CantidadComidasInvalida":
                    comidas.RemoveAt(0);
                    break;
                case "DosPredeterminadas":
                    opciones[1]!["esPredeterminada"] = true;
                    break;
                case "AlimentoInexistente":
                    item["alimentoCodigo"] = "CODIGO_INEXISTENTE_QA";
                    break;
                case "UnidadIncorrecta":
                    item["unidadMedida"] = 999;
                    break;
                case "CantidadNegativa":
                    item["cantidad"] = -1m;
                    break;
                case "PrecisionInvalida":
                    item["cantidad"] = 1.001m;
                    break;
                case "OrdenDuplicado":
                    items[1]!["orden"] = item["orden"]!.GetValue<int>();
                    break;
                case "SumaObjetivosInvalida":
                    comida["objetivoCalorias"] = 999m;
                    break;
                default:
                    throw new ArgumentException(nameof(escenario));
            }

            File.WriteAllText(ruta, raiz.ToJsonString());
        }

        var provider = archivos.CrearProvider(archivos.CrearCatalogo());
        Assert.Throws<InvalidOperationException>(() => provider.Obtener());
    }

    [Fact]
    public void Obtener_ArchivoFaltante_RechazaCarga()
    {
        using var archivos = new ArchivosPrueba();
        File.Delete(archivos.RutaPlantilla1800);
        var provider = archivos.CrearProvider(archivos.CrearCatalogo());
        Assert.Throws<FileNotFoundException>(() => provider.Obtener());
    }

    private sealed class ArchivosPrueba : IDisposable
    {
        private readonly string _raiz;
        private readonly IHostEnvironment _environment;

        public ArchivosPrueba()
        {
            var origen = EncontrarDatosIniciales();
            _raiz = Path.Combine(Path.GetTempPath(), $"thresh_plantillas_{Guid.NewGuid():N}");
            try
            {
                foreach (var carpeta in new[] { "CatalogoV1", "PlantillasDietasV1" })
                {
                    var destino = Path.Combine(_raiz, "DatosIniciales", carpeta);
                    Directory.CreateDirectory(destino);
                    foreach (var archivo in Directory.GetFiles(Path.Combine(origen, carpeta), "*.json"))
                    {
                        File.Copy(archivo, Path.Combine(destino, Path.GetFileName(archivo)));
                    }
                }
                _environment = new EntornoPrueba { ContentRootPath = _raiz };
            }
            catch
            {
                if (Directory.Exists(_raiz)) Directory.Delete(_raiz, true);
                throw;
            }
        }

        public string RutaPlantilla1800 => Path.Combine(
            _raiz, "DatosIniciales", "PlantillasDietasV1", "plan-1800.json");

        public CatalogoInicialProvider CrearCatalogo() => new(_environment);

        public PlantillasInicialesProvider CrearProvider(CatalogoInicialProvider catalogo)
            => new(_environment, catalogo);

        private static string EncontrarDatosIniciales()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory);
                 dir is not null; dir = dir.Parent)
            {
                var datos = Path.Combine(dir.FullName, "DatosIniciales");
                if (Directory.Exists(Path.Combine(datos, "CatalogoV1")) &&
                    Directory.Exists(Path.Combine(datos, "PlantillasDietasV1")))
                    return datos;
            }
            throw new DirectoryNotFoundException("No se encontraron los datos iniciales de THRESH.");
        }

        public void Dispose()
        {
            if (Directory.Exists(_raiz)) Directory.Delete(_raiz, true);
        }
    }

    private sealed class EntornoPrueba : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = "NutriApi.Tests";
        public string ContentRootPath { get; set; } = string.Empty;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
