using NutriApi.Calculos.PlanificacionNutricional;
using NutriApi.DTOs.Dietas;
using NutriApi.Utilidades;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Dietas;

namespace NutriApi.Services.Dietas;

internal sealed class CambiosDietaEditor(bool previsualizacion, bool vincularPlanificacion = false,
    bool conservarObjetivosOmitidos = false)
{
    private readonly HashSet<int> _comidasVistas = [];
    private readonly HashSet<int> _menusVistos = [];
    private readonly HashSet<int> _itemsVistos = [];

    public List<ErrorDietaEditorDto> Errores { get; } = [];

    public List<ErrorDietaEditorDto> Advertencias { get; } = [];

    internal List<ComidaParaCompararMenus> ComidasParaComparar { get; } = [];

    public static ErrorDietaEditorDto? ValidarColecciones(GuardarDietaEditorDto dto)
    {
        if (dto.Comidas is null || dto.Comidas.Count > LimitesEditorDieta.Comidas)
        {
            return new("ComidasInvalidas", "comidas", "Enviá una lista de hasta 20 comidas.");
        }

        var cantidadItems = 0;
        for (var c = 0; c < dto.Comidas.Count; c++)
        {
            var comida = dto.Comidas[c];
            if (comida?.Menus is null || comida.Menus.Count > LimitesEditorDieta.MenusPorComida)
            {
                return new("MenusInvalidos", $"comidas[{c}].menus", "Enviá una lista de hasta 20 menús por comida.");
            }

            for (var m = 0; m < comida.Menus.Count; m++)
            {
                var items = comida.Menus[m]?.Items;
                var campo = $"comidas[{c}].menus[{m}].items";
                if (items is null || items.Count > LimitesEditorDieta.AlimentosPorMenu || items.Any(i => i is null))
                {
                    return new("ItemsInvalidos", campo, "Enviá hasta 50 alimentos válidos por menú.");
                }

                cantidadItems += items.Count;
                if (cantidadItems > LimitesEditorDieta.AlimentosPorDieta)
                {
                    return new("ItemsInvalidos", "comidas", "La dieta admite hasta 2000 alimentos.");
                }
            }
        }

        return null;
    }

    public static int[] ObtenerAlimentosSolicitados(GuardarDietaEditorDto dto) =>
        dto.Comidas!.SelectMany(c => c!.Menus!)
            .SelectMany(m => m!.Items!)
            .Select(i => i!.AlimentoId)
            .Where(id => id > 0)
            .Distinct()
            .ToArray();

    public Dieta Preparar(
        GuardarDietaEditorDto dto,
        Dieta? original,
        IReadOnlyDictionary<int, Alimento> alimentos
    )
    {
        if ((!previsualizacion && string.IsNullOrWhiteSpace(dto.Nombre)) || dto.Nombre?.Trim().Length > 150)
        {
            Errores.Add(new("NombreInvalido", "nombre", "Ingresá un nombre de hasta 150 caracteres."));
        }

        if ((!previsualizacion && dto.FechaInicio.GetValueOrDefault() == default)
            || (dto.FechaInicio.HasValue && dto.FechaFin < dto.FechaInicio))
        {
            Errores.Add(new("VigenciaInvalida", "fechaInicio", "La dieta requiere una fecha de inicio y una vigencia válida."));
        }

        ValidarLongitud(dto.Descripcion, 1000, "descripcion");
        ValidarLongitud(dto.ObservacionesGenerales, 3000, "observacionesGenerales");
        ValidarObjetivos(dto.Objetivos, "objetivos");

        var comidasExistentes = original?.Comidas.ToDictionary(c => c.Id) ?? [];
        var clavesComidas = new HashSet<string>(StringComparer.Ordinal);
        var dieta = new Dieta
        {
            Nombre = dto.Nombre?.Trim() ?? string.Empty,
            Descripcion = dto.Descripcion?.Trim(),
            FechaInicio = dto.FechaInicio.GetValueOrDefault(),
            FechaFin = dto.FechaFin,
            ObservacionesGenerales = dto.ObservacionesGenerales?.Trim(),
            ObjetivoCalorias = conservarObjetivosOmitidos && dto.Objetivos is null ? original?.ObjetivoCalorias : dto.Objetivos?.Calorias,
            ObjetivoProteinas = conservarObjetivosOmitidos && dto.Objetivos is null ? original?.ObjetivoProteinas : dto.Objetivos?.Proteinas,
            ObjetivoCarbohidratos = conservarObjetivosOmitidos && dto.Objetivos is null ? original?.ObjetivoCarbohidratos : dto.Objetivos?.Carbohidratos,
            ObjetivoGrasas = conservarObjetivosOmitidos && dto.Objetivos is null ? original?.ObjetivoGrasas : dto.Objetivos?.Grasas
        };

        for (var i = 0; i < dto.Comidas!.Count; i++)
        {
            var campo = $"comidas[{i}]";
            var comida = dto.Comidas[i]!;
            var existente = BuscarExistente(comida.Id, comidasExistentes, _comidasVistas, campo);
            if (vincularPlanificacion)
            {
                ValidarClaveBorrador(comida.Id, comida.ClaveBorrador, campo, clavesComidas, esMenu: false);
            }
            dieta.Comidas.Add(PrepararComida(comida, existente, alimentos, campo));
        }

        return dieta;
    }

    private Comida PrepararComida(
        GuardarComidaEditorDto dto,
        Comida? original,
        IReadOnlyDictionary<int, Alimento> alimentos,
        string campo
    )
    {
        if (!LeerEnum(dto.Tipo, out TipoComida tipo))
        {
            Errores.Add(new("TipoComidaInvalido", $"{campo}.tipo", "Elegí un tipo de comida válido."));
        }

        if ((!previsualizacion && string.IsNullOrWhiteSpace(dto.Nombre)) || dto.Nombre?.Trim().Length > 100)
        {
            Errores.Add(new("NombreInvalido", $"{campo}.nombre", "Ingresá un nombre de hasta 100 caracteres."));
        }

        ValidarOrden(dto.Orden, $"{campo}.orden");
        ValidarLongitud(dto.Observaciones, 1000, $"{campo}.observaciones");
        ValidarObjetivos(dto.Objetivos, $"{campo}.objetivos");

        var seccionOriginal = original?.Secciones.Single();
        var menusExistentes = seccionOriginal?.Opciones.ToDictionary(m => m.Id) ?? [];
        var seccion = new SeccionComida
        {
            Id = vincularPlanificacion ? seccionOriginal?.Id ?? 0 : 0,
            Tipo = TipoSeccionComida.General,
            Nombre = seccionOriginal?.Nombre ?? "General",
            Orden = seccionOriginal?.Orden ?? 1,
            Observaciones = seccionOriginal?.Observaciones
        };

        var predeterminados = dto.Menus!.Count(m => m!.EsPredeterminado);
        if (dto.Menus!.Count == 0)
        {
            RegistrarIncompleto("ComidaSinMenus", $"{campo}.menus", "Agregá al menos un menú a la comida.");
        }
        else if (predeterminados == 0)
        {
            RegistrarIncompleto("MenuPredeterminadoFaltante", $"{campo}.menus", "Elegí el menú predeterminado.");
        }
        else if (predeterminados > 1)
        {
            Errores.Add(new("MenuPredeterminadoInvalido", $"{campo}.menus", "Elegí un solo menú predeterminado."));
        }

        Dictionary<OpcionSeccionComida, string>? clavesMenus = vincularPlanificacion ? [] : null;
        var clavesDeclaradas = vincularPlanificacion ? new HashSet<string>(StringComparer.Ordinal) : null;
        var claveComida = !vincularPlanificacion ? null : original is not null
            ? CalculadoraComparacionMenus.ClavePersistidaComida(original.Id)
            : PlanificacionNutricionalService.ClaveValida(dto.ClaveBorrador) ? dto.ClaveBorrador : null;
        for (var i = 0; i < dto.Menus.Count; i++)
        {
            var campoMenu = $"{campo}.menus[{i}]";
            var menu = dto.Menus[i]!;
            var existente = BuscarExistente(menu.Id, menusExistentes, _menusVistos, campoMenu);
            var candidato = PrepararMenu(menu, existente, alimentos, campoMenu);
            seccion.Opciones.Add(candidato);
            if (clavesMenus is not null && menu.ClaveBorrador is { } clave
                && ValidarClaveBorrador(menu.Id, clave, campoMenu, clavesDeclaradas!, esMenu: true, claveComida))
            {
                clavesMenus.Add(candidato, clave);
            }
        }

        var comida = new Comida
        {
            Id = original?.Id ?? 0,
            Tipo = tipo,
            Nombre = dto.Nombre?.Trim() ?? string.Empty,
            Orden = dto.Orden,
            Observaciones = dto.Observaciones?.Trim(),
            ObjetivoCalorias = conservarObjetivosOmitidos && dto.Objetivos is null ? original?.ObjetivoCalorias : dto.Objetivos?.Calorias,
            ObjetivoProteinas = conservarObjetivosOmitidos && dto.Objetivos is null ? original?.ObjetivoProteinas : dto.Objetivos?.Proteinas,
            ObjetivoCarbohidratos = conservarObjetivosOmitidos && dto.Objetivos is null ? original?.ObjetivoCarbohidratos : dto.Objetivos?.Carbohidratos,
            ObjetivoGrasas = conservarObjetivosOmitidos && dto.Objetivos is null ? original?.ObjetivoGrasas : dto.Objetivos?.Grasas,
            Secciones = [seccion]
        };
        if (vincularPlanificacion)
        {
            ComidasParaComparar.Add(new(comida, dto.ClaveBorrador, clavesMenus));
        }
        return comida;
    }

    private bool ValidarClaveBorrador(int? id, string? clave, string campo, HashSet<string> vistas, bool esMenu, string? claveComida = null)
    {
        if (clave is null) return true;
        var valida = PlanificacionNutricionalService.ClaveValida(clave);
        var codigo = id.HasValue ? "ParametroIncompatible"
            : !valida ? "ClaveInvalida"
            : !vistas.Add(clave) ? esMenu ? "ClaveMenuDuplicada" : "ClaveComidaDuplicada" : null;
        if (codigo is null) return true;
        var diagnostico = MapeadorPlanificacionNutricional.Diagnostico(codigo, $"{campo}.claveBorrador", "error",
            esMenu ? claveComida : valida ? clave : null, esMenu && valida ? clave : null);
        Errores.Add(MapeadorPlanificacionNutricional.MapearErrorEditor(diagnostico));
        return false;
    }

    private OpcionSeccionComida PrepararMenu(
        GuardarMenuEditorDto dto,
        OpcionSeccionComida? original,
        IReadOnlyDictionary<int, Alimento> alimentos,
        string campo
    )
    {
        ValidarLongitud(dto.Nombre, 100, $"{campo}.nombre");
        ValidarLongitud(dto.Observaciones, 1000, $"{campo}.observaciones");
        ValidarOrden(dto.Orden, $"{campo}.orden");

        if (dto.Items!.Count == 0)
        {
            RegistrarIncompleto("MenuSinAlimentos", $"{campo}.items", "Agregá al menos un alimento al menú.");
        }

        var itemsExistentes = original?.Items.ToDictionary(i => i.Id) ?? [];
        var menu = new OpcionSeccionComida
        {
            Id = original?.Id ?? 0,
            Nombre = dto.Nombre?.Trim(),
            Orden = dto.Orden,
            Observaciones = dto.Observaciones?.Trim(),
            EsPredeterminada = dto.EsPredeterminado
        };

        for (var i = 0; i < dto.Items.Count; i++)
        {
            var campoItem = $"{campo}.items[{i}]";
            var item = dto.Items[i]!;
            var existente = BuscarExistente(item.Id, itemsExistentes, _itemsVistos, campoItem);
            var candidato = PrepararItem(item, existente, alimentos, campoItem);
            if (candidato is not null)
            {
                menu.Items.Add(candidato);
            }
        }

        return menu;
    }

    private ItemOpcionComida? PrepararItem(
        GuardarItemMenuEditorDto dto,
        ItemOpcionComida? original,
        IReadOnlyDictionary<int, Alimento> alimentos,
        string campo
    )
    {
        ValidarOrden(dto.Orden, $"{campo}.orden");
        ValidarLongitud(dto.Indicaciones, 1000, $"{campo}.indicaciones");

        if (dto.Cantidad is < 0.01m or > 99999999.99m || decimal.Round(dto.Cantidad, 2) != dto.Cantidad)
        {
            Errores.Add(new("CantidadInvalida", $"{campo}.cantidad", "Ingresá una cantidad positiva con hasta dos decimales."));
        }

        if (!alimentos.TryGetValue(dto.AlimentoId, out var alimento) || !alimento.Activo || alimento.CantidadBase <= 0)
        {
            Errores.Add(new("AlimentoNoDisponible", $"{campo}.alimentoId", "El alimento no está disponible."));
            return null;
        }

        if (!LeerEnum(dto.UnidadMedida, out UnidadMedida unidad) || unidad != alimento.UnidadBase)
        {
            Errores.Add(new("UnidadIncompatible", $"{campo}.unidadMedida", "Usá la unidad base del alimento."));
        }

        if (original is not null && original.AlimentoId != dto.AlimentoId && original.Alternativas.Count > 0)
        {
            Errores.Add(new(
                "AlimentoConAlternativas", $"{campo}.alimentoId",
                "Cambiá este alimento desde el editor avanzado para revisar sus alternativas."
            ));
        }

        return new ItemOpcionComida
        {
            Id = original?.Id ?? 0,
            AlimentoId = alimento.Id,
            Alimento = alimento,
            Cantidad = dto.Cantidad,
            UnidadMedida = unidad,
            Orden = dto.Orden,
            Indicaciones = dto.Indicaciones?.Trim(),
            Alternativas = original?.Alternativas.ToList() ?? []
        };
    }

    private T? BuscarExistente<T>(
        int? id, IReadOnlyDictionary<int, T> existentes, HashSet<int> vistos, string campo
    ) where T : class
    {
        if (!id.HasValue)
        {
            return null;
        }

        if (id <= 0 || !existentes.TryGetValue(id.Value, out var existente) || !vistos.Add(id.Value))
        {
            Errores.Add(new("IdInvalido", $"{campo}.id", "El identificador está repetido o no pertenece a este elemento del plan."));
            return null;
        }

        return existente;
    }

    private void RegistrarIncompleto(string codigo, string campo, string mensaje)
    {
        var destino = previsualizacion ? Advertencias : Errores;
        destino.Add(new(codigo, campo, mensaje));
    }

    private void ValidarLongitud(string? valor, int maximo, string campo)
    {
        if (valor?.Trim().Length > maximo)
        {
            Errores.Add(new("TextoDemasiadoLargo", campo, $"El texto admite hasta {maximo} caracteres."));
        }
    }

    private void ValidarOrden(int orden, string campo)
    {
        if (orden < 0)
        {
            Errores.Add(new("OrdenInvalido", campo, "El orden debe ser mayor o igual a cero."));
        }
    }

    private void ValidarObjetivos(ObjetivosDietaEditorDto? objetivos, string campo)
    {
        if (objetivos is null)
        {
            return;
        }

        ValidarObjetivo(objetivos.Calorias, $"{campo}.calorias");
        ValidarObjetivo(objetivos.Proteinas, $"{campo}.proteinas");
        ValidarObjetivo(objetivos.Carbohidratos, $"{campo}.carbohidratos");
        ValidarObjetivo(objetivos.Grasas, $"{campo}.grasas");
    }

    private void ValidarObjetivo(decimal? objetivo, string campo)
    {
        if (objetivo is decimal valor && (valor is < 0m or > 99999999.99m || decimal.Round(valor, 2) != valor))
        {
            Errores.Add(new("ObjetivoInvalido", campo, "Ingresá un objetivo entre 0 y 99999999,99 con hasta dos decimales."));
        }
    }

    private static bool LeerEnum<T>(string? texto, out T valor) where T : struct, Enum =>
        Enum.TryParse(texto, ignoreCase: true, out valor)
        && string.Equals(Enum.GetName(valor), texto, StringComparison.OrdinalIgnoreCase);
}
