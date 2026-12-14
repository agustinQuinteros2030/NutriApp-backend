using System.Text;
using System.Text.Json;
using NutriApi.DTOs.Dietas;
using NutriApi.DTOs.InteligenciaArtificial;
using NutriApi.DTOs.PlantillasDietas;
using NutriApp.Enums;

namespace NutriApi.Services.InteligenciaArtificial;

public static class MapeadorDietaIA
{
    private const int MaxBytesRespuesta = 65536;

    // ==========================================
    // MAPEAR PROPUESTA
    // ==========================================

    public static CrearDietaDesdeContenidoDto? Mapear(
        string json,
        GenerarDietaIADto dto,
        ContextoNutricionalIA contexto
    )
    {
        if (string.IsNullOrWhiteSpace(json)
            || Encoding.UTF8.GetByteCount(json)
                > MaxBytesRespuesta)
        {
            return null;
        }

        try
        {
            using var documento = JsonDocument.Parse(
                json,

                new JsonDocumentOptions
                {
                    MaxDepth = 16
                }
            );

            var raiz = documento.RootElement;

            if (!CamposExactos(
                raiz,
                "versionFormato",
                "comidas"))
            {
                return null;
            }

            var version = raiz.GetProperty(
                "versionFormato"
            );

            if (version.ValueKind != JsonValueKind.Number
                || !version.TryGetInt32(out var numeroVersion)
                || numeroVersion != EsquemaDietaIA.VersionFormato)
            {
                return null;
            }

            var comidasJson = raiz.GetProperty("comidas");

            if (comidasJson.ValueKind != JsonValueKind.Array
                || comidasJson.GetArrayLength()
                    != dto.TiposComida.Length)
            {
                return null;
            }

            var tiposSolicitados =
                dto.TiposComida.ToHashSet();

            var comidas =
                new Dictionary<int, PlantillaComidaDto>();

            var obligatoriosCubiertos =
                new HashSet<int>();

            foreach (var comidaJson in
                comidasJson.EnumerateArray())
            {
                if (!CamposExactos(
                    comidaJson,
                    "tipo",
                    "menus"))
                {
                    return null;
                }

                var tipoJson =
                    comidaJson.GetProperty("tipo");

                if (tipoJson.ValueKind
                        != JsonValueKind.Number
                    || !tipoJson.TryGetInt32(out var tipo)
                    || !tiposSolicitados.Contains(tipo)
                    || comidas.ContainsKey(tipo))
                {
                    return null;
                }

                var menusJson =
                    comidaJson.GetProperty("menus");

                if (menusJson.ValueKind
                        != JsonValueKind.Array
                    || menusJson.GetArrayLength()
                        != dto.OpcionesPorComida)
                {
                    return null;
                }

                var seccion = new PlantillaSeccionDto
                {
                    Nombre = "General",

                    Tipo = (int)TipoSeccionComida.General,

                    Orden = 1
                };

                HashSet<int>? alimentosComunes = null;

                var ordenMenu = 1;

                foreach (var menuJson in
                    menusJson.EnumerateArray())
                {
                    var menu = MapearMenu(
                        menuJson,
                        contexto,
                        ordenMenu
                    );

                    if (menu is null)
                    {
                        return null;
                    }

                    seccion.Opciones.Add(menu);

                    // Alimentos presentes en todos
                    // los menús de esta comida.

                    var idsMenu = menu.Items
                        .Select(i => i.AlimentoId)
                        .ToHashSet();

                    if (alimentosComunes is null)
                    {
                        alimentosComunes = idsMenu;
                    }
                    else
                    {
                        alimentosComunes.IntersectWith(
                            idsMenu
                        );
                    }

                    ordenMenu++;
                }

                if (alimentosComunes is not null)
                {
                    obligatoriosCubiertos.UnionWith(
                        alimentosComunes
                    );
                }

                comidas.Add(
                    tipo,

                    new PlantillaComidaDto
                    {
                        Nombre = ObtenerNombreComida(tipo),

                        Tipo = tipo,

                        Secciones = [seccion]
                    }
                );
            }

            // ======================================
            // VALIDAR ALIMENTOS OBLIGATORIOS
            // ======================================

            var obligatorios = contexto.Alimentos
                .Where(a => a.EsObligatorio)
                .Select(a => a.AlimentoId);

            if (obligatorios.Any(id =>
                !obligatoriosCubiertos.Contains(id)))
            {
                return null;
            }

            // ======================================
            // ORDENAR SEGUN SOLICITUD
            // ======================================

            var comidasOrdenadas =
                new List<PlantillaComidaDto>();

            for (var i = 0;
                i < dto.TiposComida.Length;
                i++)
            {
                var tipo = dto.TiposComida[i];

                if (!comidas.TryGetValue(
                    tipo,
                    out var comida))
                {
                    return null;
                }

                comida.Orden = i + 1;

                comidasOrdenadas.Add(comida);
            }

            // ======================================
            // CONSTRUIR DTO DE DIETA
            // ======================================

            return new CrearDietaDesdeContenidoDto
            {
                Nombre = dto.Nombre.Trim(),

                Descripcion =
                    string.IsNullOrWhiteSpace(dto.Descripcion)
                        ? null
                        : dto.Descripcion.Trim(),

                FechaInicio = dto.FechaInicio,

                FechaFin = dto.FechaFin,

                Contenido = new PlantillaDietaContenidoDto
                {
                    ObjetivoCalorias =
                        dto.ObjetivoCalorias,

                    ObjetivoProteinas =
                        dto.ObjetivoProteinas,

                    ObjetivoCarbohidratos =
                        dto.ObjetivoCarbohidratos,

                    ObjetivoGrasas =
                        dto.ObjetivoGrasas,

                    Comidas = comidasOrdenadas
                }
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // ==========================================
    // MAPEAR MENU
    // ==========================================

    private static PlantillaOpcionDto? MapearMenu(
        JsonElement menuJson,
        ContextoNutricionalIA contexto,
        int ordenMenu
    )
    {
        if (!CamposExactos(menuJson, "alimentos"))
        {
            return null;
        }

        var alimentosJson =
            menuJson.GetProperty("alimentos");

        if (alimentosJson.ValueKind
                != JsonValueKind.Array
            || alimentosJson.GetArrayLength() < 1
            || alimentosJson.GetArrayLength()
                > EsquemaDietaIA.MaxAlimentosPorMenu)
        {
            return null;
        }

        var menu = new PlantillaOpcionDto
        {
            Nombre = $"Menú {ordenMenu}",

            Orden = ordenMenu,

            EsPredeterminada = ordenMenu == 1
        };

        var alimentosUtilizados =
            new HashSet<int>();

        var ordenItem = 1;

        foreach (var alimentoJson in
            alimentosJson.EnumerateArray())
        {
            if (!CamposExactos(
                alimentoJson,
                "referencia",
                "cantidad"))
            {
                return null;
            }

            var referenciaJson =
                alimentoJson.GetProperty("referencia");

            if (referenciaJson.ValueKind
                != JsonValueKind.String)
            {
                return null;
            }

            var referencia =
                referenciaJson.GetString();

            if (string.IsNullOrWhiteSpace(referencia))
            {
                return null;
            }

            var alimento =
                contexto.ResolverReferencia(
                    referencia
                );

            if (alimento is null)
            {
                return null;
            }

            // No permitir alimentos duplicados
            // dentro de un mismo menú.

            if (!alimentosUtilizados.Add(
                alimento.AlimentoId))
            {
                return null;
            }

            var cantidadJson =
                alimentoJson.GetProperty("cantidad");

            if (cantidadJson.ValueKind
                    != JsonValueKind.Number
                || !cantidadJson.TryGetDecimal(
                    out var cantidad))
            {
                return null;
            }

            if (!CantidadValida(
                cantidad,
                alimento.UnidadBase))
            {
                return null;
            }

            menu.Items.Add(
                new PlantillaItemDto
                {
                    AlimentoId = alimento.AlimentoId,

                    Cantidad = cantidad,

                    UnidadMedida =
                        (int)alimento.UnidadBase,

                    Orden = ordenItem,

                    Alternativas = []
                }
            );

            ordenItem++;
        }

        return menu;
    }

    // ==========================================
    // VALIDAR CANTIDADES
    // ==========================================

    private static bool CantidadValida(
        decimal cantidad,
        UnidadMedida unidad
    )
    {
        if (cantidad < 0.01m
            || decimal.Round(cantidad, 2) != cantidad)
        {
            return false;
        }

        return unidad switch
        {
            UnidadMedida.Gramos =>
                cantidad <= 1000m,

            UnidadMedida.Mililitros =>
                cantidad <= 1000m,

            UnidadMedida.Unidad =>
                cantidad <= 20m,

            UnidadMedida.Porcion =>
                cantidad <= 20m,

            _ => false
        };
    }

    // ==========================================
    // VALIDAR PROPIEDADES EXACTAS
    // ==========================================

    private static bool CamposExactos(
        JsonElement elemento,
        params string[] nombres
    )
    {
        if (elemento.ValueKind
            != JsonValueKind.Object)
        {
            return false;
        }

        var pendientes = nombres.ToHashSet(
            StringComparer.Ordinal
        );

        foreach (var propiedad in
            elemento.EnumerateObject())
        {
            // Rechaza propiedades desconocidas
            // y propiedades duplicadas.

            if (!pendientes.Remove(propiedad.Name))
            {
                return false;
            }
        }

        return pendientes.Count == 0;
    }

    // ==========================================
    // NOMBRES DE COMIDAS
    // ==========================================

    private static string ObtenerNombreComida(
        int tipo
    )
    {
        return (TipoComida)tipo switch
        {
            TipoComida.Desayuno => "Desayuno",

            TipoComida.MediaManana => "Media mañana",

            TipoComida.Almuerzo => "Almuerzo",

            TipoComida.Merienda => "Merienda",

            TipoComida.Cena => "Cena",

            TipoComida.Colacion => "Colación",

            TipoComida.PreEntreno => "Pre entreno",

            TipoComida.PostEntreno => "Post entreno",

            _ => "Otra comida"
        };
    }
}