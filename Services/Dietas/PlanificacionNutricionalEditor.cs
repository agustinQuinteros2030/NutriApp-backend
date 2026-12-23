using System.Text;
using NutriApi.Calculos.PlanificacionNutricional;
using NutriApi.DTOs.Dietas;
using NutriApi.Utilidades;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Dietas;
using static NutriApi.Services.Dietas.MapeadorPlanificacionNutricional;

namespace NutriApi.Services.Dietas;

internal static class PlanificacionNutricionalEditor
{
    internal enum Operacion { Conservar, Reemplazar, Quitar }

    internal const string ConflictoObjetivos =
        "El cambio modifica objetivos de una planificación guardada. Reemplazá o quitá la planificación desde el editor.";
    internal const string ConflictoComidas =
        "El cambio modifica las comidas de una distribución guardada. Reemplazá o quitá la planificación desde el editor.";

    internal sealed record Fila(Comida Candidata, string ContenidoJson);
    internal sealed record Reemplazo(string ContenidoJson, bool TieneDistribucion, IReadOnlyList<Fila> Comidas);
    internal sealed record Preparacion(Reemplazo? Plan, IReadOnlyList<ErrorDietaEditorDto> Errores);
    internal sealed record Entrada(SolicitudPlanificacionNutricionalDto? Solicitud, MedicionPesoPlanificacionV1? Peso, ErrorDietaEditorDto? Error);

    internal static (Operacion Operacion, ErrorDietaEditorDto? Error) LeerOperacion(GuardarDietaEditorDto dto)
    {
        var operacion = dto.OperacionPlanificacionNutricional switch
        {
            null => dto.PlanificacionNutricional is null ? Operacion.Conservar : Operacion.Reemplazar,
            "conservar" => Operacion.Conservar,
            "reemplazar" => Operacion.Reemplazar,
            "quitar" => Operacion.Quitar,
            _ => (Operacion?)null
        };
        return operacion is { } op && ((op == Operacion.Reemplazar) == (dto.PlanificacionNutricional is not null))
            && (dto.ReferenciaPesoPlanificacion is null || op == Operacion.Reemplazar)
            ? (op, null)
            : (Operacion.Conservar, new("OperacionPlanificacionInvalida", "operacionPlanificacionNutricional",
                "Usá conservar, reemplazar con una configuración, o quitar. La referencia de peso solo acompaña una configuración."));
    }

    internal static async Task<Entrada> ResolverEntradaAsync(NutriAppDbContext db, int pacienteId, GuardarDietaEditorDto dto,
        TimeProvider reloj, CancellationToken token)
    {
        var plan = dto.PlanificacionNutricional!;
        if (dto.ReferenciaPesoPlanificacion is not { } referencia)
            return new(plan, PesoManual(plan.Antropometria?.PesoKg), null);

        var hoy = CalendarioSeguimiento.FechaLocal(reloj.GetUtcNow().UtcDateTime);
        if (referencia.Fecha == default || referencia.Fecha > hoy || referencia.PesoKg <= 0m
            || referencia.Origen is not ("RegistroDiario" or "SeguimientoSemanal")
            || (plan.Antropometria?.PesoKg is decimal pesoEnviado && pesoEnviado != referencia.PesoKg))
        {
            return new(null, null, new("ReferenciaPesoInvalida", "referenciaPesoPlanificacion",
                "Enviá una referencia de peso válida y coherente con la configuración."));
        }
        var peso = await PlanificacionNutricionalService.LeerPesoAsync(db, pacienteId, referencia.Fecha, referencia.Fecha, token);
        if (peso is null || peso.Origen != referencia.Origen || peso.PesoKg != referencia.PesoKg)
        {
            return new(null, null, new("ReferenciaPesoNoDisponible", "referenciaPesoPlanificacion",
                "El peso ya no coincide con el registro disponible para este paciente. Volvé a consultar el contexto."));
        }
        return new(plan with { Antropometria = (plan.Antropometria ?? new()) with { PesoKg = peso.PesoKg } },
            new(peso.PesoKg, peso.Fecha, peso.Origen), null);
    }

    internal static Preparacion PrepararReemplazo(Entrada entrada, Dieta candidato, IReadOnlyList<ComidaParaCompararMenus> comidas,
        EstadoDieta estado, CancellationToken token)
    {
        var calculo = PlanificacionNutricionalService.Ejecutar(entrada.Solicitud!, token);
        if (calculo.Publico.Datos is not { } dto)
            return new(null, calculo.Publico.Errores.Select(MapearErrorEditor).ToArray());

        var errores = (dto.ObjetivoCalorico?.Diagnosticos ?? []).Concat(dto.Macronutrientes?.Diagnosticos ?? [])
            .Concat(dto.Distribucion?.Diagnosticos ?? []).Concat(dto.Distribucion?.Comidas.SelectMany(c => c.Diagnosticos) ?? [])
            .Concat(dto.Energia?.Metodos.SelectMany(m => m.Diagnosticos.Where(d => d.Codigo == "DatoInvalido")) ?? [])
            .Where(d => (d.Gravedad == "error" && d.Codigo != "GastoDiarioNoDisponible")
                || d.Codigo is "PesoOpcionalInvalido" or "ObjetivoOpcionalInvalido")
            .Distinct().Select(MapearErrorEditor).ToList();
        if (errores.Count > 0) return new(null, errores);

        var reparto = calculo.Distribucion;
        var completo = EstaCompleta(calculo);
        if (!completo && estado != EstadoDieta.Borrador)
        {
            return Fallo("PlanificacionParcialRequiereBorrador", "planificacionNutricional",
                "La planificación parcial se puede guardar en una dieta en borrador.");
        }

        var macros = calculo.Macronutrientes;
        var objetivos = reparto?.ObjetivosDiariosOriginales ?? (macros is not null ? ObjetivosDiariosDistribucionMacros.Desde(macros)
            : new(calculo.Objetivo?.ObjetivoSinRedondearKcal));
        var diarios = RedondearObjetivos(objetivos with { CaloriasKcal = objetivos.CaloriasKcal ?? calculo.Objetivo?.ObjetivoSinRedondearKcal });
        ValidarLimite(diarios, "planificacionNutricional.objetivos", errores);
        var filas = new List<(Comida Comida, PlanificacionComidaV1 Datos)>();
        ConfiguracionDistribucionV1? configuracionDistribucion = null;
        if (reparto is not null && calculo.ConfiguracionDistribucion is { } configuracion)
        {
            configuracionDistribucion = new(configuracion.Modalidad, calculo.ObjetivosDistribucionExplicitos, configuracion.DeclaradaCompleta);
            var porClave = comidas.Select(c => (Clave: c.Clave ?? CalculadoraComparacionMenus.ClavePersistidaComida(c.Comida.Id), c.Comida))
                .Where(c => c.Clave is not null).ToDictionary(c => c.Clave!, c => c.Comida, StringComparer.Ordinal);
            var resultados = reparto.Comidas.ToDictionary(c => c.Clave!, StringComparer.Ordinal);
            foreach (var fila in configuracion.Comidas ?? [])
            {
                var clave = fila!.Clave!;
                if (!porClave.TryGetValue(clave, out var comida))
                {
                    errores.Add(MapearErrorEditor(Diagnostico("ReferenciaPlanificacionObsoleta", "distribucion.comidas", "error", clave)));
                    continue;
                }
                var resultado = resultados[clave];
                var aplicados = RedondearObjetivos(new(resultado.ObjetivoCaloricoKcal, resultado.Gramos.Proteinas,
                    resultado.Gramos.Carbohidratos, resultado.Gramos.Grasas));
                ValidarLimite(aplicados, "distribucion.comidas", errores, clave);
                filas.Add((comida, new(fila with { Clave = null }, resultado with { Clave = null }, aplicados)));
            }
            if ((RepartoCompleto(reparto) || configuracion.DeclaradaCompleta) && filas.Count != comidas.Count)
            {
                errores.Add(new("DistribucionSinTodasLasComidas", "distribucion.comidas",
                    "Incluí todas las comidas del candidato para guardar un reparto completo."));
            }
        }
        if (errores.Count > 0) return new(null, errores);

        var estadoSnapshot = completo ? "completa" : TieneResultados(calculo, diarios) ? "parcial" : "pendiente";
        var gramosExactos = macros is null ? null : new ValoresMacros(macros.GramosSinRedondear.Proteinas,
            macros.GramosSinRedondear.Carbohidratos, macros.GramosSinRedondear.Grasas);
        var pesoParaMacros = calculo.MacrosEfectivos is not { } efectivos ? null
            : calculo.ConfiguracionMacros?.PesoKg is { } manual ? PesoManual(manual) : entrada.Peso;
        var referencia = calculo.ConfiguracionObjetivo;
        var gastoExacto = referencia?.MetodoEnergeticoId is { } id
            ? calculo.Energia?.Metodos.Single(m => m.Id == id).EstimacionDiariaSinRedondearKcal
            : referencia?.GastoDiarioKcal;
        var snapshot = new PlanificacionNutricionalV1(estadoSnapshot, calculo.Antropometria, entrada.Peso, pesoParaMacros, calculo.Energia,
            gastoExacto, calculo.ConfiguracionObjetivo, calculo.Objetivo, calculo.Objetivo?.ObjetivoSinRedondearKcal, calculo.ConfiguracionMacros,
            calculo.MacrosEfectivos?.ObjetivoCaloricoKcal, macros, gramosExactos, configuracionDistribucion,
            reparto is null ? null : reparto with { Comidas = [] }, diarios);
        var json = SnapshotPlanificacionNutricional.Serializar(snapshot);
        var registros = filas.Select(f => new Fila(f.Comida, SnapshotPlanificacionNutricional.Serializar(f.Datos))).ToArray();
        if (Encoding.UTF8.GetByteCount(json) > 98_304 || registros.Any(r => Encoding.UTF8.GetByteCount(r.ContenidoJson) > 12_288))
            return Fallo("PlanificacionDemasiadoGrande", "planificacionNutricional", "La configuración excede el tamaño admitido.");

        AplicarObjetivos(candidato, diarios);
        foreach (var (comida, datos) in filas) AplicarObjetivos(comida, datos.ObjetivosAplicados);
        return new(new(json, reparto is not null, registros), []);
    }

    internal static string? ValidarConservacion(Dieta original, Dieta candidato)
    {
        if (original.PlanificacionNutricional is not { } plan) return null;
        if (plan.TieneDistribucion && !original.Comidas.Select(c => c.Id).ToHashSet().SetEquals(candidato.Comidas.Select(c => c.Id)))
            return ConflictoComidas;
        if (!ObjetivosDiariosCompatibles(plan, Objetivos(candidato))) return ConflictoObjetivos;
        var candidatas = candidato.Comidas.Where(c => c.Id > 0).ToDictionary(c => c.Id);
        foreach (var fila in plan.Comidas)
        {
            if (!candidatas.TryGetValue(fila.ComidaId, out var comida)) return ConflictoComidas;
            if (!ObjetivosComidaCompatibles(fila, Objetivos(comida))) return ConflictoObjetivos;
        }
        return null;
    }

    internal static bool ObjetivosDiariosCompatibles(PlanificacionNutricionalDieta? plan, ObjetivosDiariosDistribucionMacros actuales) =>
        plan is null || SnapshotPlanificacionNutricional.Leer(plan)?.ObjetivosAplicados is { } guardados && Coinciden(guardados, actuales);

    internal static bool ObjetivosComidaCompatibles(PlanificacionNutricionalComida? plan, ObjetivosDiariosDistribucionMacros actuales) =>
        plan is null || SnapshotPlanificacionNutricional.Leer(plan)?.ObjetivosAplicados is { } guardados && Coinciden(guardados, actuales);

    internal static ObjetivosDiariosDistribucionMacros Objetivos(Dieta d) =>
        new(d.ObjetivoCalorias, d.ObjetivoProteinas, d.ObjetivoCarbohidratos, d.ObjetivoGrasas);
    internal static ObjetivosDiariosDistribucionMacros Objetivos(Comida c) =>
        new(c.ObjetivoCalorias, c.ObjetivoProteinas, c.ObjetivoCarbohidratos, c.ObjetivoGrasas);

    private static bool Coinciden(ObjetivosDiariosDistribucionMacros esperados, ObjetivosDiariosDistribucionMacros actuales) =>
        (esperados.CaloriasKcal is null || esperados.CaloriasKcal == actuales.CaloriasKcal)
        && (esperados.ProteinasG is null || esperados.ProteinasG == actuales.ProteinasG)
        && (esperados.CarbohidratosG is null || esperados.CarbohidratosG == actuales.CarbohidratosG)
        && (esperados.GrasasG is null || esperados.GrasasG == actuales.GrasasG);

    private static void AplicarObjetivos(Dieta d, ObjetivosDiariosDistribucionMacros o)
    {
        d.ObjetivoCalorias = o.CaloriasKcal ?? d.ObjetivoCalorias;
        d.ObjetivoProteinas = o.ProteinasG ?? d.ObjetivoProteinas;
        d.ObjetivoCarbohidratos = o.CarbohidratosG ?? d.ObjetivoCarbohidratos;
        d.ObjetivoGrasas = o.GrasasG ?? d.ObjetivoGrasas;
    }

    private static void AplicarObjetivos(Comida c, ObjetivosDiariosDistribucionMacros o)
    {
        c.ObjetivoCalorias = o.CaloriasKcal ?? c.ObjetivoCalorias;
        c.ObjetivoProteinas = o.ProteinasG ?? c.ObjetivoProteinas;
        c.ObjetivoCarbohidratos = o.CarbohidratosG ?? c.ObjetivoCarbohidratos;
        c.ObjetivoGrasas = o.GrasasG ?? c.ObjetivoGrasas;
    }

    private static ObjetivosDiariosDistribucionMacros RedondearObjetivos(ObjetivosDiariosDistribucionMacros o) => new(
        PrecisionPlanificacion.Redondear(o.CaloriasKcal), PrecisionPlanificacion.Redondear(o.ProteinasG),
        PrecisionPlanificacion.Redondear(o.CarbohidratosG), PrecisionPlanificacion.Redondear(o.GrasasG));

    private static void ValidarLimite(ObjetivosDiariosDistribucionMacros o, string campo, List<ErrorDietaEditorDto> errores, string? clave = null)
    {
        if (new[] { o.CaloriasKcal, o.ProteinasG, o.CarbohidratosG, o.GrasasG }.Any(v => v is < 0m or > 99_999_999.99m))
            errores.Add(new("ObjetivoCalculadoFueraDeRango", campo, "El objetivo calculado está fuera del rango admitido por la dieta.")
            { ClaveComida = clave });
    }

    private static bool RepartoCompleto(ResultadoDistribucionMacros reparto) =>
        reparto.Estado is EstadoDistribucionMacros.CompletaEquilibrada or EstadoDistribucionMacros.CompletaConDiferencias
            or EstadoDistribucionMacros.CompletaSinReferencias;

    private static bool EstaCompleta(PlanificacionNutricionalService.Calculo c) =>
        c.Objetivo is not { Disponible: false } && c.Macronutrientes is not { EsCompleto: false }
        && (c.Distribucion is null || RepartoCompleto(c.Distribucion))
        && (c.Energia is null || c.Objetivo is not null || c.Macronutrientes is not null || c.Distribucion is not null
            || c.Energia.Metodos.Any(m => m.EstimacionDiariaKcal.HasValue));

    private static bool TieneResultados(PlanificacionNutricionalService.Calculo c, ObjetivosDiariosDistribucionMacros d) =>
        d.CaloriasKcal.HasValue || d.ProteinasG.HasValue || d.CarbohidratosG.HasValue || d.GrasasG.HasValue
        || c.Energia?.Metodos.Any(m => m.Disponible) == true || c.Energia?.MasaLibreGrasa.Disponible == true
        || c.Distribucion?.Comidas.Any(m => m.ObjetivoCaloricoKcal.HasValue || m.SubtotalCaloriasDerivadasKcal.HasValue
            || m.CaloriasDerivadasKcal.HasValue) == true;

    private static MedicionPesoPlanificacionV1? PesoManual(decimal? peso) =>
        peso is decimal valor ? new(valor, null, "Manual") : null;

    private static Preparacion Fallo(string codigo, string campo, string mensaje) => new(null, [new(codigo, campo, mensaje)]);
}
