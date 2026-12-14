using Microsoft.EntityFrameworkCore;
using NutriApi.Calculos;
using NutriApi.DTOs.PlantillasDietas;
using NutriApp.Data;
using NutriApp.Enums;

namespace NutriApi.Services.PlantillasDietas;

public sealed class ValidadorPlantillaDieta
{
    private readonly NutriAppDbContext _context;

    public ValidadorPlantillaDieta(
        NutriAppDbContext context
    )
    {
        _context = context;
    }

    // ==========================================
    // VALIDAR GUARDADO
    // ==========================================

    public async Task<string?> ValidarGuardadoAsync(
        int nutricionistaId,
        GuardarPlantillaDietaDto dto,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(dto.Nombre))
        {
            return "El nombre de la plantilla es obligatorio.";
        }

        if (dto.Nombre.Trim().Length > 150)
        {
            return "El nombre no puede superar los 150 caracteres.";
        }

        if (dto.Descripcion?.Trim().Length > 500)
        {
            return "La descripción no puede superar los 500 caracteres.";
        }

        var contenido = dto.Contenido;

        if (contenido is null || !EstructuraValida(contenido))
        {
            return "La estructura de la plantilla no es válida.";
        }

        var existeNutricionista = await _context.Nutricionistas
            .AsNoTracking()
            .AnyAsync(
                n => n.Id == nutricionistaId,
                cancellationToken
            );

        if (!existeNutricionista)
        {
            return "El nutricionista no existe.";
        }

        var errorCampos = ValidarCamposContenido(contenido);

        if (errorCampos is not null)
        {
            return errorCampos;
        }

        return await ValidarContenidoAsync(
            nutricionistaId,
            contenido,
            cancellationToken
        );
    }

    // ==========================================
    // VALIDAR CONTENIDO NUTRICIONAL
    // ==========================================

    internal async Task<string?> ValidarContenidoAsync(
        int nutricionistaId,
        PlantillaDietaContenidoDto contenido,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var errorLimites = ValidarLimitesContenido(contenido);

        if (errorLimites is not null)
        {
            return errorLimites;
        }

        if (!ObjetivosNutricionalesValidos(
            contenido.ObjetivoCalorias,
            contenido.ObjetivoProteinas,
            contenido.ObjetivoCarbohidratos,
            contenido.ObjetivoGrasas))
        {
            return "La plantilla contiene objetivos nutricionales diarios inválidos.";
        }

        // ======================================
        // VALIDAR ESTRUCTURA NUTRICIONAL
        // ======================================

        foreach (var comida in contenido.Comidas)
        {
            if (!ObjetivosNutricionalesValidos(
                comida.ObjetivoCalorias,
                comida.ObjetivoProteinas,
                comida.ObjetivoCarbohidratos,
                comida.ObjetivoGrasas))
            {
                return $"La comida '{comida.Nombre}' contiene objetivos nutricionales inválidos.";
            }

            if (!Enum.IsDefined(typeof(TipoComida), comida.Tipo))
            {
                return "La plantilla contiene un tipo de comida inválido.";
            }

            foreach (var seccion in comida.Secciones)
            {
                if (!Enum.IsDefined(
                    typeof(TipoSeccionComida),
                    seccion.Tipo))
                {
                    return "La plantilla contiene un tipo de sección inválido.";
                }

                if (seccion.Opciones.Count(
                    o => o.EsPredeterminada) > 1)
                {
                    return "La plantilla contiene una sección con más de una opción predeterminada.";
                }

                foreach (var opcion in seccion.Opciones)
                {
                    foreach (var item in opcion.Items)
                    {
                        if (!Enum.IsDefined(
                            typeof(UnidadMedida),
                            item.UnidadMedida))
                        {
                            return "La plantilla contiene una unidad de medida inválida.";
                        }

                        if (item.Cantidad <= 0)
                        {
                            return "La plantilla contiene un ítem con una cantidad inválida.";
                        }

                        var alternativasDuplicadas = item
                            .Alternativas
                            .GroupBy(a => a.AlimentoId)
                            .Any(g => g.Count() > 1);

                        if (alternativasDuplicadas)
                        {
                            return "La plantilla contiene alternativas duplicadas.";
                        }
                    }
                }
            }
        }

        // ======================================
        // OBTENER TODOS LOS ITEMS
        // ======================================

        var items = contenido.Comidas
            .SelectMany(c => c.Secciones)
            .SelectMany(s => s.Opciones)
            .SelectMany(o => o.Items)
            .ToList();

        var alimentosIds = items
            .Select(i => i.AlimentoId)
            .Concat(
                items.SelectMany(i => i.Alternativas)
                    .Select(a => a.AlimentoId)
            )
            .Distinct()
            .ToList();

        // ======================================
        // ALIMENTOS + OWNERSHIP
        // ======================================

        var alimentos = await _context.Alimentos
            .AsNoTracking()
            .Where(a =>
                alimentosIds.Contains(a.Id)
                && a.NutricionistaId == nutricionistaId
                && a.Activo
            )
            .ToDictionaryAsync(
                a => a.Id,
                cancellationToken
            );

        if (alimentos.Count != alimentosIds.Count)
        {
            return "La plantilla utiliza uno o más alimentos inexistentes, inactivos o pertenecientes a otro nutricionista.";
        }

        // ======================================
        // GRUPOS DE EQUIVALENCIAS + OWNERSHIP
        // ======================================

        var gruposIds = items
            .SelectMany(i => i.Alternativas)
            .Select(a => a.GrupoEquivalenciaId)
            .Distinct()
            .ToList();

        var grupos = await _context.GruposEquivalencias
            .AsNoTracking()
            .Where(g =>
                gruposIds.Contains(g.Id)
                && g.NutricionistaId == nutricionistaId
            )
            .ToDictionaryAsync(
                g => g.Id,
                cancellationToken
            );

        if (grupos.Count != gruposIds.Count)
        {
            return "La plantilla utiliza grupos de equivalencia que ya no están disponibles.";
        }

        // ======================================
        // MEMBRESÍAS DE EQUIVALENCIAS
        // ======================================

        var equivalencias = await _context.EquivalenciasAlimentos
            .AsNoTracking()
            .Where(e =>
                gruposIds.Contains(e.GrupoEquivalenciaId)
                && alimentosIds.Contains(e.AlimentoId)
                && e.Activa
            )
            .Select(e => new
            {
                e.GrupoEquivalenciaId,
                e.AlimentoId
            })
            .ToListAsync(cancellationToken);

        var membresiasValidas = equivalencias
            .Select(e => (
                e.GrupoEquivalenciaId,
                e.AlimentoId
            ))
            .ToHashSet();

        // ======================================
        // VALIDAR ITEMS Y ALTERNATIVAS
        // ======================================

        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var alimentoOrigen = alimentos[item.AlimentoId];

            if ((UnidadMedida)item.UnidadMedida
                != alimentoOrigen.UnidadBase)
            {
                return $"La unidad de medida del alimento '{alimentoOrigen.Nombre}' ya no coincide con su unidad base.";
            }

            if (alimentoOrigen.CantidadBase <= 0)
            {
                return $"El alimento '{alimentoOrigen.Nombre}' no posee una cantidad base válida.";
            }

            foreach (var alternativa in item.Alternativas)
            {
                if (!alternativa.Activa)
                {
                    continue;
                }

                var alimentoDestino =
                    alimentos[alternativa.AlimentoId];

                var grupo =
                    grupos[alternativa.GrupoEquivalenciaId];

                if (alimentoOrigen.Id == alimentoDestino.Id)
                {
                    return "La plantilla contiene un alimento como alternativa de sí mismo.";
                }

                if (!grupo.Activo)
                {
                    return $"El grupo de equivalencias '{grupo.Nombre}' está inactivo.";
                }

                if (!Enum.IsDefined(grupo.Criterio))
                {
                    return $"El grupo '{grupo.Nombre}' posee un criterio inválido.";
                }

                if (!membresiasValidas.Contains(
                        (grupo.Id, alimentoOrigen.Id))
                    || !membresiasValidas.Contains(
                        (grupo.Id, alimentoDestino.Id)))
                {
                    return $"Los alimentos '{alimentoOrigen.Nombre}' y '{alimentoDestino.Nombre}' ya no pertenecen al mismo grupo de equivalencias seleccionado.";
                }

                if (alimentoDestino.CantidadBase <= 0)
                {
                    return $"El alimento '{alimentoDestino.Nombre}' no posee una cantidad base válida.";
                }

                var valorOrigen =
                    CalculadoraEquivalencias.ObtenerValorCriterio(
                        alimentoOrigen,
                        grupo.Criterio
                    );

                var valorDestino =
                    CalculadoraEquivalencias.ObtenerValorCriterio(
                        alimentoDestino,
                        grupo.Criterio
                    );

                if (!valorOrigen.HasValue
                    || valorOrigen.Value <= 0
                    || !valorDestino.HasValue
                    || valorDestino.Value <= 0)
                {
                    return $"No se puede calcular la equivalencia entre '{alimentoOrigen.Nombre}' y '{alimentoDestino.Nombre}'.";
                }
            }
        }

        return null;
    }

    // ==========================================
    // VALIDAR ESTRUCTURA
    // ==========================================

    internal static bool EstructuraValida(
        PlantillaDietaContenidoDto contenido
    )
    {
        if (contenido.Comidas is null)
        {
            return false;
        }

        foreach (var comida in contenido.Comidas)
        {
            if (comida is null || comida.Secciones is null)
            {
                return false;
            }

            foreach (var seccion in comida.Secciones)
            {
                if (seccion is null || seccion.Opciones is null)
                {
                    return false;
                }

                foreach (var opcion in seccion.Opciones)
                {
                    if (opcion is null || opcion.Items is null)
                    {
                        return false;
                    }

                    foreach (var item in opcion.Items)
                    {
                        if (item is null
                            || item.Alternativas is null
                            || item.Alternativas.Any(a => a is null))
                        {
                            return false;
                        }
                    }
                }
            }
        }

        if (contenido.Suplementacion is not null
            && (contenido.Suplementacion.Items is null
                || contenido.Suplementacion.Items.Any(i => i is null)))
        {
            return false;
        }

        return true;
    }

    // ==========================================
    // VALIDAR LÍMITES DE CONTENIDO
    // ==========================================

    private static string? ValidarLimitesContenido(
        PlantillaDietaContenidoDto contenido
    )
    {
        if (contenido.Comidas.Count > 20)
        {
            return "La plantilla no puede superar las 20 comidas.";
        }

        var totalItems = 0;

        var totalAlternativas = 0;

        foreach (var comida in contenido.Comidas)
        {
            if (comida.Secciones.Count > 20)
            {
                return "Una comida no puede superar las 20 secciones.";
            }

            foreach (var seccion in comida.Secciones)
            {
                if (seccion.Opciones.Count > 20)
                {
                    return "Una sección no puede superar las 20 opciones.";
                }

                foreach (var opcion in seccion.Opciones)
                {
                    if (opcion.Items.Count > 50)
                    {
                        return "Una opción no puede superar los 50 alimentos.";
                    }

                    totalItems += opcion.Items.Count;

                    if (totalItems > 2000)
                    {
                        return "La plantilla no puede superar los 2000 ítems.";
                    }

                    foreach (var item in opcion.Items)
                    {
                        if (item.Alternativas.Count > 20)
                        {
                            return "Un alimento no puede superar las 20 alternativas.";
                        }

                        totalAlternativas += item.Alternativas.Count;

                        if (totalAlternativas > 5000)
                        {
                            return "La plantilla supera el límite total de alternativas.";
                        }
                    }
                }
            }
        }

        if (contenido.Suplementacion?.Items.Count > 50)
        {
            return "La plantilla no puede superar los 50 suplementos.";
        }

        return null;
    }

    // ==========================================
    // VALIDAR CAMPOS DE CONTENIDO
    // ==========================================

    internal static string? ValidarCamposContenido(
        PlantillaDietaContenidoDto contenido
    )
    {
        if (contenido.ObservacionesGenerales?.Length > 3000)
        {
            return "Las observaciones generales superan el límite permitido.";
        }

        foreach (var comida in contenido.Comidas)
        {
            if (!NombreValido(comida.Nombre, 100)
                || !OrdenValido(comida.Orden)
                || comida.Observaciones?.Length > 1000)
            {
                return "La plantilla contiene datos de comida inválidos.";
            }

            foreach (var seccion in comida.Secciones)
            {
                if (!NombreValido(seccion.Nombre, 100)
                    || !OrdenValido(seccion.Orden)
                    || seccion.Observaciones?.Length > 1000)
                {
                    return "La plantilla contiene una sección inválida.";
                }

                foreach (var opcion in seccion.Opciones)
                {
                    if (!NombreValido(opcion.Nombre, 100)
                        || !OrdenValido(opcion.Orden)
                        || opcion.Observaciones?.Length > 1000)
                    {
                        return "La plantilla contiene una opción inválida.";
                    }

                    foreach (var item in opcion.Items)
                    {
                        if (item.AlimentoId <= 0
                            || item.Cantidad < 0.01m
                            || item.Cantidad > 999999m
                            || decimal.Round(item.Cantidad, 2)
                                != item.Cantidad
                            || !OrdenValido(item.Orden)
                            || item.Indicaciones?.Length > 1000)
                        {
                            return "La plantilla contiene un ítem alimenticio inválido.";
                        }

                        foreach (var alternativa in item.Alternativas)
                        {
                            if (alternativa.AlimentoId <= 0
                                || alternativa.GrupoEquivalenciaId <= 0)
                            {
                                return "La plantilla contiene una alternativa inválida.";
                            }
                        }
                    }
                }
            }
        }

        // ======================================
        // HIDRATACIÓN
        // ======================================

        if (contenido.Hidratacion is not null)
        {
            var hidratacion = contenido.Hidratacion;

            if (hidratacion.MililitrosDiarios is < 1 or > 20000
                || hidratacion.VasosDiarios is < 1 or > 100
                || hidratacion.Observaciones?.Length > 1000)
            {
                return "La plantilla contiene datos de hidratación inválidos.";
            }
        }

        // ======================================
        // SUPLEMENTACIÓN
        // ======================================

        if (contenido.Suplementacion is not null)
        {
            var suplementacion = contenido.Suplementacion;

            if (suplementacion.ObservacionesGenerales?.Length > 1000)
            {
                return "Las observaciones de suplementación son inválidas.";
            }

            foreach (var item in suplementacion.Items)
            {
                if (!NombreValido(item.Nombre, 150)
                    || item.Cantidad is < 0.01m or > 99999999.99m
                    || (
                        item.Cantidad.HasValue
                        && decimal.Round(item.Cantidad.Value, 2)
                            != item.Cantidad.Value
                    )
                    || item.Unidad?.Length > 50
                    || item.Momento?.Length > 150
                    || item.Indicaciones?.Length > 1000
                    || !OrdenValido(item.Orden))
                {
                    return "La plantilla contiene un suplemento inválido.";
                }
            }
        }

        return null;
    }

    // ==========================================
    // VALIDAR NOMBRES
    // ==========================================

    private static bool NombreValido(
        string? nombre,
        int longitudMaxima
    )
    {
        return !string.IsNullOrWhiteSpace(nombre)
            && nombre.Length <= longitudMaxima;
    }

    // ==========================================
    // VALIDAR ORDEN
    // ==========================================

    private static bool OrdenValido(int orden)
    {
        return orden >= 1 && orden <= 100;
    }

    // ==========================================
    // VALIDAR OBJETIVOS NUTRICIONALES
    // ==========================================

    private static bool ObjetivosNutricionalesValidos(
        params decimal?[] valores
    )
    {
        return valores.All(valor =>
            !valor.HasValue
            || (
                valor.Value >= 0m
                && valor.Value <= 99999999.99m
                && decimal.Round(valor.Value, 2) == valor.Value
            )
        );
    }
}