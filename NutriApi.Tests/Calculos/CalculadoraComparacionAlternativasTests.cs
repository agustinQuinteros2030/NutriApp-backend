using NutriApi.Calculos;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Dietas;
using Xunit;

namespace NutriApi.Tests.Calculos;

public class CalculadoraComparacionAlternativasTests
{
    // ==========================================
    // TOLERANCIA CALORICA
    // ==========================================

    [Theory]
    [InlineData(0, true)]
    [InlineData(9999, true)]
    [InlineData(10000, true)]
    [InlineData(10001, false)]
    public void Calcular_DiferenciaCalorica_EvaluaTolerancia(
        int diferenciaCentesimas,
        bool dentroDeRango)
    {
        decimal diferencia = diferenciaCentesimas / 100m;

        var dieta = CrearDieta(
            CrearSeccion(
                CrearOpcion(200m, true),
                CrearOpcion(200m + diferencia)
            )
        );

        var resultado =
            CalculadoraComparacionAlternativas.Calcular(dieta);

        var seccion = Assert.Single(resultado.Secciones);

        Assert.Equal(100m, resultado.ToleranciaCalorias);

        Assert.Equal<decimal?>(200m, seccion.CaloriasMinimas);

        Assert.Equal<decimal?>(
            200m + diferencia,
            seccion.CaloriasMaximas
        );

        Assert.Equal<decimal?>(
            diferencia,
            seccion.DiferenciaCalorias
        );

        Assert.Equal<bool?>(
            dentroDeRango,
            seccion.CumpleTolerancia
        );

        Assert.Equal(
            dentroDeRango ? "DentroDeRango" : "FueraDeRango",
            seccion.Estado
        );

        Assert.Equal(1, resultado.SeccionesComparadas);

        Assert.Equal(
            dentroDeRango ? 0 : 1,
            resultado.SeccionesFueraDeRango
        );

        Assert.Equal<bool?>(
            dentroDeRango,
            resultado.CumpleTolerancia
        );

        if (dentroDeRango)
        {
            Assert.Empty(resultado.Advertencias);
        }
        else
        {
            var advertencia = Assert.Single(resultado.Advertencias);

            Assert.Contains("Almuerzo", advertencia);
            Assert.Contains("Proteinas", advertencia);
            Assert.Contains("kcal", advertencia);
        }
    }

    // ==========================================
    // COMPARACION DE TODAS LAS OPCIONES
    // ==========================================

    [Fact]
    public void Calcular_MultiplesOpciones_ComparaMinimoYMaximo()
    {
        var dieta = CrearDieta(
            CrearSeccion(
                CrearOpcion(250m, true),
                CrearOpcion(175m),
                CrearOpcion(325m)
            )
        );

        var resultado =
            CalculadoraComparacionAlternativas.Calcular(dieta);

        var seccion = Assert.Single(resultado.Secciones);

        Assert.Equal(3, seccion.CantidadOpciones);

        Assert.Equal<decimal?>(175m, seccion.CaloriasMinimas);
        Assert.Equal<decimal?>(325m, seccion.CaloriasMaximas);
        Assert.Equal<decimal?>(150m, seccion.DiferenciaCalorias);

        Assert.Equal("FueraDeRango", seccion.Estado);
        Assert.Equal<bool?>(false, seccion.CumpleTolerancia);
        Assert.Equal<bool?>(false, resultado.CumpleTolerancia);

        Assert.Single(resultado.Advertencias);
    }

    // ==========================================
    // OPCIONES CON MULTIPLES ALIMENTOS
    // ==========================================

    [Fact]
    public void Calcular_OpcionesConMultiplesAlimentos_SumaCalorias()
    {
        var primeraOpcion = CrearOpcion(200m, true);
        primeraOpcion.Items.Add(CrearItem(100m));

        var segundaOpcion = CrearOpcion(250m);
        segundaOpcion.Items.Add(CrearItem(100m));

        var dieta = CrearDieta(
            CrearSeccion(primeraOpcion, segundaOpcion)
        );

        var resultado =
            CalculadoraComparacionAlternativas.Calcular(dieta);

        var seccion = Assert.Single(resultado.Secciones);

        Assert.Equal<decimal?>(300m, seccion.CaloriasMinimas);
        Assert.Equal<decimal?>(350m, seccion.CaloriasMaximas);
        Assert.Equal<decimal?>(50m, seccion.DiferenciaCalorias);

        Assert.Equal("DentroDeRango", seccion.Estado);
        Assert.Equal<bool?>(true, seccion.CumpleTolerancia);

        Assert.Empty(resultado.Advertencias);
    }

    // ==========================================
    // DATOS NUTRICIONALES INCOMPLETOS
    // ==========================================

    [Theory]
    [InlineData("SinAlimentos")]
    [InlineData("CaloriasNulas")]
    [InlineData("ProteinasNulas")]
    [InlineData("CarbohidratosNulos")]
    [InlineData("GrasasNulas")]
    [InlineData("UnidadIncompatible")]
    [InlineData("AlimentoNulo")]
    public void Calcular_OpcionIncompleta_NoEvaluaComparacion(
        string escenario)
    {
        var opcionValida = CrearOpcion(200m, true);
        var opcionInvalida = CrearOpcion(250m);

        var item = opcionInvalida.Items.First();

        switch (escenario)
        {
            case "SinAlimentos":
                opcionInvalida.Items.Clear();
                break;

            case "CaloriasNulas":
                item.Alimento.Calorias = null;
                break;

            case "ProteinasNulas":
                item.Alimento.Proteinas = null;
                break;

            case "CarbohidratosNulos":
                item.Alimento.Carbohidratos = null;
                break;

            case "GrasasNulas":
                item.Alimento.Grasas = null;
                break;

            case "UnidadIncompatible":
                item.UnidadMedida = UnidadMedida.Mililitros;
                break;

            case "AlimentoNulo":
                item.Alimento = null!;
                break;

            default:
                throw new ArgumentException(nameof(escenario));
        }

        var dieta = CrearDieta(
            CrearSeccion(opcionValida, opcionInvalida)
        );

        var resultado =
            CalculadoraComparacionAlternativas.Calcular(dieta);

        var seccion = Assert.Single(resultado.Secciones);

        Assert.Equal(2, seccion.CantidadOpciones);
        Assert.Equal("DatosIncompletos", seccion.Estado);

        Assert.Null(seccion.CaloriasMinimas);
        Assert.Null(seccion.CaloriasMaximas);
        Assert.Null(seccion.DiferenciaCalorias);
        Assert.Null(seccion.CumpleTolerancia);

        var valida = Assert.Single(
            seccion.Opciones.Where(o => o.EsPredeterminada)
        );

        Assert.True(valida.CalculoCompleto);
        Assert.Equal<decimal?>(200m, valida.Calorias);

        var invalida = Assert.Single(
            seccion.Opciones.Where(o => !o.EsPredeterminada)
        );

        Assert.False(invalida.CalculoCompleto);
        Assert.Null(invalida.Calorias);

        Assert.Equal(0, resultado.SeccionesComparadas);
        Assert.Equal(0, resultado.SeccionesFueraDeRango);
        Assert.Null(resultado.CumpleTolerancia);

        var advertencia = Assert.Single(resultado.Advertencias);

        Assert.Contains("faltan datos nutricionales", advertencia);
    }

    // ==========================================
    // SECCIONES SIN ALTERNATIVAS
    // ==========================================

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Calcular_UnaSolaOpcion_NoGeneraComparacion(
        bool calculoCompleto)
    {
        var opcion = CrearOpcion(200m, true);

        if (!calculoCompleto)
        {
            opcion.Items.Clear();
        }

        var dieta = CrearDieta(
            CrearSeccion(opcion)
        );

        var resultado =
            CalculadoraComparacionAlternativas.Calcular(dieta);

        var seccion = Assert.Single(resultado.Secciones);

        Assert.Equal(1, seccion.CantidadOpciones);
        Assert.Equal("SinAlternativas", seccion.Estado);

        Assert.Null(seccion.DiferenciaCalorias);
        Assert.Null(seccion.CumpleTolerancia);

        var opcionResultado = Assert.Single(seccion.Opciones);

        Assert.Equal(
            calculoCompleto,
            opcionResultado.CalculoCompleto
        );

        Assert.Equal<decimal?>(
            calculoCompleto ? 200m : null,
            opcionResultado.Calorias
        );

        Assert.Equal(0, resultado.SeccionesComparadas);
        Assert.Equal(0, resultado.SeccionesFueraDeRango);
        Assert.Null(resultado.CumpleTolerancia);

        Assert.Empty(resultado.Advertencias);
    }

    // ==========================================
    // SECCIONES SIN OPCIONES
    // ==========================================

    [Fact]
    public void Calcular_SeccionSinOpciones_GeneraAdvertencia()
    {
        var dieta = CrearDieta(CrearSeccion());

        var resultado =
            CalculadoraComparacionAlternativas.Calcular(dieta);

        var seccion = Assert.Single(resultado.Secciones);

        Assert.Equal(0, seccion.CantidadOpciones);
        Assert.Empty(seccion.Opciones);

        Assert.Equal("SinOpciones", seccion.Estado);
        Assert.Null(seccion.CumpleTolerancia);

        Assert.Equal(0, resultado.SeccionesComparadas);
        Assert.Equal(0, resultado.SeccionesFueraDeRango);
        Assert.Null(resultado.CumpleTolerancia);

        var advertencia = Assert.Single(resultado.Advertencias);

        Assert.Contains("no tiene opciones configuradas", advertencia);
    }

    // ==========================================
    // DIETAS SIN SECCIONES
    // ==========================================

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Calcular_SinSecciones_NoGeneraComparaciones(
        bool tieneComida)
    {
        var dieta = CrearDieta();

        if (!tieneComida)
        {
            dieta.Comidas.Clear();
        }

        var resultado =
            CalculadoraComparacionAlternativas.Calcular(dieta);

        Assert.Equal(dieta.Id, resultado.DietaId);
        Assert.Equal(dieta.Nombre, resultado.NombreDieta);

        Assert.Empty(resultado.Secciones);
        Assert.Empty(resultado.Advertencias);

        Assert.Equal(0, resultado.SeccionesComparadas);
        Assert.Equal(0, resultado.SeccionesFueraDeRango);
        Assert.Null(resultado.CumpleTolerancia);
    }

    // ==========================================
    // EVALUACION GLOBAL
    // ==========================================

    [Theory]
    [InlineData("DentroDeRango", false, 2, 1, 1)]
    [InlineData("FueraDeRango", false, 2, 2, 2)]
    [InlineData("SinOpciones", null, 1, 1, 2)]
    [InlineData("DatosIncompletos", null, 1, 1, 2)]
    [InlineData("SinAlternativas", false, 1, 1, 1)]
    public void Calcular_MultiplesSecciones_EvaluaResultadoGlobal(
        string segundoEstado,
        bool? cumplimientoEsperado,
        int comparadas,
        int fueraDeRango,
        int advertencias)
    {
        var primeraSeccion = CrearSeccion(
            CrearOpcion(200m, true),
            CrearOpcion(350m)
        );

        var segundaSeccion = segundoEstado switch
        {
            "DentroDeRango" => CrearSeccion(
                CrearOpcion(200m, true),
                CrearOpcion(250m)
            ),

            "FueraDeRango" => CrearSeccion(
                CrearOpcion(200m, true),
                CrearOpcion(400m)
            ),

            "SinOpciones" => CrearSeccion(),

            "DatosIncompletos" => CrearSeccion(
                CrearOpcion(200m, true),
                new OpcionSeccionComida()
            ),

            "SinAlternativas" => CrearSeccion(
                CrearOpcion(200m, true)
            ),

            _ => throw new ArgumentException(nameof(segundoEstado))
        };

        primeraSeccion.Id = 1;
        segundaSeccion.Id = 2;

        var dieta = CrearDieta(
            primeraSeccion,
            segundaSeccion
        );

        var resultado =
            CalculadoraComparacionAlternativas.Calcular(dieta);

        Assert.Equal(2, resultado.Secciones.Count);

        Assert.Equal(
            "FueraDeRango",
            resultado.Secciones[0].Estado
        );

        Assert.Equal(
            segundoEstado,
            resultado.Secciones[1].Estado
        );

        Assert.Equal(comparadas, resultado.SeccionesComparadas);
        Assert.Equal(fueraDeRango, resultado.SeccionesFueraDeRango);
        Assert.Equal(advertencias, resultado.Advertencias.Count);

        Assert.Equal(
            cumplimientoEsperado,
            resultado.CumpleTolerancia
        );
    }

    [Fact]
    public void Calcular_SeccionNoComparable_NoImpideEvaluarLasRestantes()
    {
        var primera = CrearSeccion(
            CrearOpcion(200m, true),
            CrearOpcion(250m)
        );

        var segunda = CrearSeccion(
            CrearOpcion(100m, true),
            CrearOpcion(180m)
        );

        var tercera = CrearSeccion(
            new OpcionSeccionComida
            {
                EsPredeterminada = true
            }
        );

        var dieta = CrearDieta(primera, segunda, tercera);

        var resultado =
            CalculadoraComparacionAlternativas.Calcular(dieta);

        Assert.Equal(3, resultado.Secciones.Count);
        Assert.Equal(2, resultado.SeccionesComparadas);
        Assert.Equal(0, resultado.SeccionesFueraDeRango);

        Assert.Equal<bool?>(true, resultado.CumpleTolerancia);

        Assert.Contains(resultado.Secciones, s =>
            s.Estado == "SinAlternativas"
        );

        Assert.Empty(resultado.Advertencias);
    }

    // ==========================================
    // ORDENAMIENTO Y MAPEO
    // ==========================================

    [Fact]
    public void Calcular_ElementosDesordenados_OrdenaPorOrdenEId()
    {
        var opcion1 = CrearOpcion(200m, true);
        opcion1.Id = 20;
        opcion1.Orden = 1;
        opcion1.Nombre = "Pollo";

        var opcion2 = CrearOpcion(250m);
        opcion2.Id = 10;
        opcion2.Orden = 1;
        opcion2.Nombre = "Carne";

        var opcion3 = CrearOpcion(280m);
        opcion3.Id = 5;
        opcion3.Orden = 2;
        opcion3.Nombre = "Atun";

        var seccion1 = CrearSeccion(
            opcion3,
            opcion1,
            opcion2
        );

        seccion1.Id = 20;
        seccion1.Orden = 1;
        seccion1.Nombre = "Proteinas";

        var seccion2 = CrearSeccion(CrearOpcion(100m));
        seccion2.Id = 10;
        seccion2.Orden = 1;
        seccion2.Nombre = "Carbohidratos";

        var seccion3 = CrearSeccion(CrearOpcion(150m));
        seccion3.Id = 30;
        seccion3.Orden = 1;

        var dieta = new Dieta
        {
            Id = 50,
            Nombre = "Dieta de prueba",

            Comidas = new List<Comida>
            {
                new Comida
                {
                    Id = 2,
                    Orden = 1,
                    Nombre = "Cena",

                    Secciones = new List<SeccionComida>
                    {
                        seccion3
                    }
                },

                new Comida
                {
                    Id = 1,
                    Orden = 1,
                    Nombre = "Almuerzo",

                    Secciones = new List<SeccionComida>
                    {
                        seccion1,
                        seccion2
                    }
                }
            }
        };

        var resultado =
            CalculadoraComparacionAlternativas.Calcular(dieta);

        Assert.Equal(50, resultado.DietaId);
        Assert.Equal("Dieta de prueba", resultado.NombreDieta);

        Assert.Equal(
            new[] { 10, 20, 30 },
            resultado.Secciones.Select(s => s.SeccionId).ToArray()
        );

        var seccion = Assert.Single(
            resultado.Secciones.Where(s => s.SeccionId == 20)
        );

        Assert.Equal(1, seccion.ComidaId);
        Assert.Equal("Almuerzo", seccion.NombreComida);
        Assert.Equal("Proteinas", seccion.NombreSeccion);

        Assert.Equal(
            new[] { 10, 20, 5 },
            seccion.Opciones.Select(o => o.OpcionId).ToArray()
        );

        var predeterminada = Assert.Single(
            seccion.Opciones.Where(o => o.EsPredeterminada)
        );

        Assert.Equal(20, predeterminada.OpcionId);
        Assert.Equal("Pollo", predeterminada.Nombre);
        Assert.Equal<decimal?>(200m, predeterminada.Calorias);

        Assert.True(predeterminada.CalculoCompleto);
    }

    // ==========================================
    // DIETA NULA
    // ==========================================

    [Fact]
    public void Calcular_DietaNula_LanzaExcepcion()
    {
        var excepcion = Assert.Throws<ArgumentNullException>(() =>
            CalculadoraComparacionAlternativas.Calcular(null!)
        );

        Assert.Equal("dieta", excepcion.ParamName);
    }

    // ==========================================
    // METODOS AUXILIARES
    // ==========================================

    private static Dieta CrearDieta(
        params SeccionComida[] secciones)
    {
        return new Dieta
        {
            Id = 1,
            Nombre = "Dieta de prueba",

            Comidas = new List<Comida>
            {
                new Comida
                {
                    Id = 1,
                    Nombre = "Almuerzo",
                    Tipo = TipoComida.Almuerzo,
                    Orden = 1,

                    Secciones = secciones.ToList()
                }
            }
        };
    }

    private static SeccionComida CrearSeccion(
        params OpcionSeccionComida[] opciones)
    {
        return new SeccionComida
        {
            Nombre = "Proteinas",
            Orden = 1,
            Opciones = opciones.ToList()
        };
    }

    private static OpcionSeccionComida CrearOpcion(
        decimal calorias,
        bool predeterminada = false)
    {
        return new OpcionSeccionComida
        {
            EsPredeterminada = predeterminada,

            Items = new List<ItemOpcionComida>
            {
                CrearItem(calorias)
            }
        };
    }

    private static ItemOpcionComida CrearItem(decimal calorias)
    {
        return new ItemOpcionComida
        {
            Cantidad = 100m,
            UnidadMedida = UnidadMedida.Gramos,

            Alimento = new Alimento
            {
                Nombre = "Alimento de prueba",
                CantidadBase = 100m,
                UnidadBase = UnidadMedida.Gramos,
                Calorias = calorias,
                Proteinas = 20m,
                Carbohidratos = 10m,
                Grasas = 5m
            }
        };
    }
}