using System.Globalization;
using Microsoft.EntityFrameworkCore;
using NutriApi.Calculos.PlanificacionNutricional;
using NutriApi.DTOs.Dietas;
using NutriApi.DTOs.RegistroDiario;
using NutriApi.Services.RegistroDiario;
using NutriApi.Utilidades;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Dietas;
using static NutriApi.Services.Dietas.MapeadorPlanificacionNutricional;
using static NutriApi.Utilidades.CalendarioSeguimiento;

namespace NutriApi.Services.Dietas;

public sealed class PlanificacionNutricionalService(NutriAppDbContext context, TimeProvider reloj) : IPlanificacionNutricionalService
{
    public Task<ContextoPlanificacionNutricionalDto?> ObtenerContextoAsync(int nutricionistaId, int pacienteId, CancellationToken token) =>
        ConcurrenciaDietaPaciente.LeerInstantaneaAsync(context, () => LeerContextoAsync(nutricionistaId, pacienteId, token), token);

    private async Task<ContextoPlanificacionNutricionalDto?> LeerContextoAsync(int nutricionistaId, int pacienteId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var hoy = FechaLocal(reloj.GetUtcNow().UtcDateTime);
        var paciente = await context.Pacientes.AsNoTracking().Where(p => p.Id == pacienteId && p.NutricionistaId == nutricionistaId)
            .Select(p => new
            {
                p.FechaNacimiento,
                Altura = p.Perfil == null ? null : p.Perfil.Altura,
                PesoInicial = p.Perfil == null ? null : p.Perfil.PesoInicial
            }).SingleOrDefaultAsync(token);
        if (paciente is null) return null;

        var peso = await LeerPesoAsync(context, pacienteId, hoy, null, token);
        var objetivos = await context.Dietas.AsNoTracking()
            .Where(d => d.PacienteId == pacienteId && d.Estado == EstadoDieta.Activa && d.FechaInicio <= hoy
                && (d.FechaFin == null || d.FechaFin >= hoy))
            .OrderByDescending(d => d.Version).ThenByDescending(d => d.Id)
            .Select(d => new ObjetivosPlanificacionDto(d.ObjetivoCalorias, d.ObjetivoProteinas, d.ObjetivoCarbohidratos, d.ObjetivoGrasas))
            .FirstOrDefaultAsync(token);

        return new(hoy, peso is null ? null : new(peso.PesoKg, peso.Fecha, peso.Origen),
            paciente.PesoInicial is > 0m ? new(paciente.PesoInicial.Value, null, "PerfilInicial") : null,
            paciente.Altura is >= .50m and <= 2.50m ? paciente.Altura * 100m : null,
            Edad(paciente.FechaNacimiento, hoy), null, null, null, null, objetivos, MetodosSoportados(),
            new(Modalidades<ModalidadObjetivoCalorico>(), Modalidades<ModalidadMacronutriente>(), Modalidades<ModalidadDistribucionMacros>(),
                [Nombre(SexoEcuacionEnergetica.Masculino), Nombre(SexoEcuacionEnergetica.Femenino)]),
            new(LimitesEditorDieta.Comidas, LimitesEditorDieta.MenusPorComida, LimitesEditorDieta.AlimentosPorMenu,
                LimitesEditorDieta.AlimentosPorDieta, LimitesEditorDieta.LongitudClave));
    }

    public async Task<ResultadoSolicitudPlanificacion?> CalcularAsync(int nutricionistaId, int pacienteId,
        SolicitudPlanificacionNutricionalDto solicitud, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!await context.Pacientes.AsNoTracking().AnyAsync(p => p.Id == pacienteId && p.NutricionistaId == nutricionistaId, token))
        {
            return null;
        }
        return Ejecutar(solicitud, token).Publico;
    }

    internal static async Task<PesoDiarioDto?> LeerPesoAsync(NutriAppDbContext db, int pacienteId, DateOnly hasta,
        DateOnly? desde, CancellationToken token)
    {
        var diario = await db.RegistrosDiariosPacientes.AsNoTracking()
            .Where(r => r.PacienteId == pacienteId && r.Fecha <= hasta && (desde == null || r.Fecha >= desde) && r.PesoKg > 0m)
            .OrderByDescending(r => r.Fecha).ThenByDescending(r => r.Id)
            .Select(r => new PesoDiarioDto(r.Fecha, r.PesoKg!.Value, PesoRegistrado.OrigenRegistroDiario))
            .FirstOrDefaultAsync(token);
        var hastaUtc = InicioDiaUtc(hasta.AddDays(1));
        var desdeUtc = desde is { } dia ? InicioDiaUtc(dia) : (DateTime?)null;
        var semanal = await db.SeguimientosSemanalesPacientes.AsNoTracking()
            .Where(s => s.PacienteId == pacienteId && s.FechaRespuesta < hastaUtc
                && (desdeUtc == null || s.FechaRespuesta >= desdeUtc) && s.PesoActual > 0m)
            .OrderByDescending(s => s.FechaRespuesta).ThenByDescending(s => s.Id)
            .Select(s => new { s.FechaRespuesta, s.PesoActual }).FirstOrDefaultAsync(token);
        return PesoRegistrado.CombinarPesosPorFecha(diario is null ? [] : [diario], semanal is null ? []
            : [new(FechaLocal(semanal.FechaRespuesta), semanal.PesoActual, PesoRegistrado.OrigenSeguimientoSemanal)]).LastOrDefault();
    }

    internal sealed record Calculo(ResultadoSolicitudPlanificacion Publico, ResultadoDistribucionMacros? Distribucion = null)
    {
        internal EntradaEnergetica? Antropometria { get; init; }
        internal ComparacionEnergetica? Energia { get; init; }
        internal EntradaObjetivoCalorico? ConfiguracionObjetivo { get; init; }
        internal ResultadoObjetivoCalorico? Objetivo { get; init; }
        internal EntradaMacronutrientes? ConfiguracionMacros { get; init; }
        internal EntradaMacronutrientes? MacrosEfectivos { get; init; }
        internal ResultadoMacronutrientes? Macronutrientes { get; init; }
        internal EntradaDistribucionMacros? ConfiguracionDistribucion { get; init; }
        internal ObjetivosDiariosDistribucionMacros? ObjetivosDistribucionExplicitos { get; init; }
    }

    internal static Calculo Ejecutar(SolicitudPlanificacionNutricionalDto solicitud, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var errores = new List<DiagnosticoPlanificacionDto>();
        var (antropometria, objetivo, macros, distribucion) = solicitud;
        if (antropometria is null && objetivo is null && macros is null && distribucion is null)
        {
            errores.Add(Diagnostico("SolicitudVacia", "planificacionNutricional", "error"));
        }

        var sexo = Leer<SexoEcuacionEnergetica>(antropometria?.Sexo, "antropometria.sexo", errores, requerido: false,
            codigo: "SexoDesconocido");
        if (sexo == SexoEcuacionEnergetica.Desconocido)
        {
            errores.Add(Diagnostico("SexoDesconocido", "antropometria.sexo", "error"));
        }
        var modalidadObjetivo = objetivo is null ? null : Leer<ModalidadObjetivoCalorico>(objetivo.Modalidad, "objetivoCalorico.modalidad", errores);
        var modalidadDistribucion = distribucion is null ? null : Leer<ModalidadDistribucionMacros>(distribucion.Modalidad, "distribucion.modalidad", errores);
        var proteina = LeerMacro(macros?.Proteinas, "proteinas", errores);
        var carbohidrato = LeerMacro(macros?.Carbohidratos, "carbohidratos", errores);
        var grasa = LeerMacro(macros?.Grasas, "grasas", errores);
        ValidarComidas(distribucion?.Comidas, errores);
        if (errores.Count > 0) return new(new(null, errores.ToArray()));

        var entradaEnergetica = antropometria is null ? null : new EntradaEnergetica(antropometria.PesoKg, antropometria.AlturaCm,
                antropometria?.EdadAnios, sexo, antropometria?.PorcentajeGrasa, antropometria?.FactorActividad,
                antropometria?.KcalPorKgPeso, antropometria?.KcalPorKgMasaLibreGrasa);
        var energia = entradaEnergetica is not null || objetivo?.MetodoEnergeticoId is not null
            ? CalculadoraEnergetica.Comparar(entradaEnergetica ?? new())
            : null;
        if (objetivo?.MetodoEnergeticoId is { } metodo && (metodo.Length > LimitesEditorDieta.LongitudClave
            || energia?.Metodos.Any(m => m.Id == metodo) != true))
        {
            return new(new(null, [Diagnostico("MetodoEnergeticoDesconocido", "objetivoCalorico.metodoEnergeticoId", "error")]));
        }
        var entradaObjetivo = objetivo is null ? null : new EntradaObjetivoCalorico(modalidadObjetivo!.Value,
            objetivo.GastoDiarioKcal, objetivo.MetodoEnergeticoId, objetivo.AjusteKcal, objetivo.AjustePorcentual, objetivo.ObjetivoManualKcal);
        var meta = entradaObjetivo is null ? null : CalculadoraObjetivoCalorico.Calcular(entradaObjetivo,
            energia, usarPrecisionEnergeticaDisponible: true);
        var pesoMacros = macros?.PesoKg ?? antropometria?.PesoKg;
        var entradaMacros = macros is null ? null : new EntradaMacronutrientes(macros.PesoKg, macros.ObjetivoCaloricoKcal,
            proteina, carbohidrato, grasa);
        var macrosEfectivos = entradaMacros is null ? null : entradaMacros with
        {
            PesoKg = pesoMacros,
            ObjetivoCaloricoKcal = macros?.ObjetivoCaloricoKcal ?? meta?.ObjetivoSinRedondearKcal
        };
        var resultadoMacros = macrosEfectivos is null ? null : CalculadoraMacronutrientes.Calcular(macrosEfectivos);
        var objetivosMacros = resultadoMacros is null ? null : ObjetivosDiariosDistribucionMacros.Desde(resultadoMacros);
        var objetivos = distribucion?.Objetivos;
        var entradaDistribucion = distribucion is null ? null : new EntradaDistribucionMacros(modalidadDistribucion!.Value,
            distribucion.Comidas?.Select(c => new ConfiguracionDistribucionComida(c!.Clave, c.PorcentajeGeneral,
                Convertir(c.Porcentajes), Convertir(c.Gramos), c.EsRestante)).ToArray(),
            new(objetivos?.Calorias ?? objetivosMacros?.CaloriasKcal ?? meta?.ObjetivoSinRedondearKcal,
                objetivos?.Proteinas ?? objetivosMacros?.ProteinasG, objetivos?.Carbohidratos ?? objetivosMacros?.CarbohidratosG,
                objetivos?.Grasas ?? objetivosMacros?.GrasasG), distribucion.DeclaradaCompleta);
        var reparto = entradaDistribucion is null ? null : CalculadoraDistribucionMacros.Calcular(entradaDistribucion);

        var objetivoDto = meta is null ? null : Mapear(meta);
        var macrosDto = resultadoMacros is null ? null : Mapear(resultadoMacros, pesoMacros);
        var repartoDto = reparto is null ? null : Mapear(reparto);
        var incompatibles = (objetivoDto?.Diagnosticos ?? []).Concat(macrosDto?.Diagnosticos ?? [])
            .Concat(repartoDto?.Diagnosticos ?? []).Concat(repartoDto?.Comidas.SelectMany(c => c.Diagnosticos) ?? [])
            .Where(d => d.Codigo is "ParametroIncompatible" or "MultiplesComidasRestantes" or "MasDeUnMacronutrienteRestante").ToArray();
        token.ThrowIfCancellationRequested();
        return incompatibles.Length > 0 ? new(new(null, incompatibles))
            : new(new(new(antropometria, energia is null ? null : Mapear(energia), objetivoDto, macrosDto, repartoDto), []), reparto)
            {
                Antropometria = entradaEnergetica, Energia = energia, ConfiguracionObjetivo = entradaObjetivo, Objetivo = meta,
                ConfiguracionMacros = entradaMacros, MacrosEfectivos = macrosEfectivos, Macronutrientes = resultadoMacros,
                ConfiguracionDistribucion = entradaDistribucion,
                ObjetivosDistribucionExplicitos = objetivos is null ? null : new(objetivos.Calorias, objetivos.Proteinas, objetivos.Carbohidratos, objetivos.Grasas)
            };
    }

    internal static async Task<ComparacionMenusPlanificacionDto> CompararCandidatoAsync(NutriAppDbContext db, int nutricionistaId,
        Dieta candidato, IReadOnlyList<ComidaParaCompararMenus> comidas, ResultadoDistribucionMacros? distribucion, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var ids = comidas.SelectMany(c => c.Comida.Secciones).SelectMany(s => s.Opciones).SelectMany(o => o.Items)
            .SelectMany(i => i.Alternativas.Where(a => a.Activa && a.Alimento?.NutricionistaId == nutricionistaId
                && a.GrupoEquivalencia?.NutricionistaId == nutricionistaId).Select(a => (Origen: i.AlimentoId, Alternativa: a))).ToArray();
        var grupos = ids.Select(i => i.Alternativa.GrupoEquivalenciaId).Distinct().ToArray();
        var alimentos = ids.SelectMany(i => new[] { i.Origen, i.Alternativa.AlimentoId }).Distinct().ToArray();
        var membresias = grupos.Length == 0 ? [] : await db.EquivalenciasAlimentos.AsNoTracking().Where(e =>
            e.Activa && grupos.Contains(e.GrupoEquivalenciaId) && alimentos.Contains(e.AlimentoId)
            && e.Alimento.NutricionistaId == nutricionistaId && e.Alimento.Activo
            && e.GrupoEquivalencia.NutricionistaId == nutricionistaId && e.GrupoEquivalencia.Activo)
            .Select(e => new { e.GrupoEquivalenciaId, e.AlimentoId }).ToArrayAsync(token);
        var resultado = CalculadoraComparacionMenus.Calcular(new(comidas, distribucion,
            membresias.Select(e => (e.GrupoEquivalenciaId, e.AlimentoId)).ToHashSet(),
            new(candidato.ObjetivoCalorias, candidato.ObjetivoProteinas, candidato.ObjetivoCarbohidratos, candidato.ObjetivoGrasas)));
        token.ThrowIfCancellationRequested();
        return Mapear(resultado);
    }

    private static void ValidarComidas(IReadOnlyList<ComidaDistribucionPlanificacionDto?>? comidas, List<DiagnosticoPlanificacionDto> errores)
    {
        if (comidas is null) return;
        if (comidas.Count > LimitesEditorDieta.Comidas)
        {
            errores.Add(Diagnostico("LimiteDeComidas", "distribucion.comidas", "error"));
            return;
        }
        var claves = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < comidas.Count; i++)
        {
            var clave = comidas[i]?.Clave;
            var campo = $"distribucion.comidas[{i}].clave";
            if (!ClaveValida(clave, permitirComidaPersistida: true))
                errores.Add(Diagnostico("ClaveInvalida", campo, "error"));
            else if (!claves.Add(clave!))
                errores.Add(Diagnostico("ClaveComidaDuplicada", campo, "error", clave));
        }
    }

    internal static bool ClaveValida(string? clave, bool permitirComidaPersistida = false)
    {
        if (clave is not { Length: > 0 and <= LimitesEditorDieta.LongitudClave }
            || !clave.All(c => char.IsAsciiLetterOrDigit(c) || c is ':' or '_' or '-' or '.')
            || !char.IsAsciiLetterOrDigit(clave[0])) return false;
        if (clave.StartsWith("menu:", StringComparison.OrdinalIgnoreCase)) return false;
        if (!clave.StartsWith("comida:", StringComparison.OrdinalIgnoreCase)) return true;
        return permitirComidaPersistida
            && int.TryParse(clave.AsSpan("comida:".Length), NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            && string.Equals(clave, CalculadoraComparacionMenus.ClavePersistidaComida(id), StringComparison.Ordinal);
    }

    private static T? Leer<T>(string? valor, string campo, List<DiagnosticoPlanificacionDto> errores, bool requerido = true,
        string codigo = "ModalidadDesconocida") where T : struct, Enum
    {
        if (valor is null && !requerido) return null;
        if (valor is { Length: > 0 and <= LimitesEditorDieta.LongitudClave }
            && Enum.TryParse<T>(valor, true, out var resultado) && Enum.IsDefined(resultado)
            && string.Equals(valor, Nombre(resultado), StringComparison.OrdinalIgnoreCase))
            return resultado;
        errores.Add(Diagnostico(codigo, campo, "error"));
        return null;
    }

    private static IndicacionMacronutriente? LeerMacro(IndicacionMacroPlanificacionDto? dto, string campo,
        List<DiagnosticoPlanificacionDto> errores) => dto is not null
        && Leer<ModalidadMacronutriente>(dto.Modalidad, $"macronutrientes.{campo}.modalidad", errores) is { } modalidad
        ? new(modalidad, dto.Valor) : null;

    private static ValoresMacros? Convertir(MacrosPlanificacionDto? dto) =>
        dto is null ? null : new(dto.Proteinas, dto.Carbohidratos, dto.Grasas);

    private static int? Edad(DateOnly? fechaNacimiento, DateOnly hoy)
    {
        if (fechaNacimiento is not DateOnly nacimiento || nacimiento == default || nacimiento > hoy) return null;
        var edad = hoy.Year - nacimiento.Year;
        return nacimiento.AddYears(edad) > hoy ? edad - 1 : edad;
    }

    private static string[] Modalidades<T>() where T : struct, Enum => Enum.GetValues<T>().Select(Nombre).ToArray();

    private static MetodoEnergeticoPlanificacionDto[] MetodosSoportados() => CalculadoraEnergetica.Comparar(new()).Metodos
        .Select(m => new MetodoEnergeticoPlanificacionDto(m.Id, m.VersionEcuacion, m.Nombre, Nombre(m.Tipo),
            m.DatosFaltantes.Select(Nombre).ToArray(), m.Tipo == TipoEstimacionEnergetica.DirectaPorKilogramo ? [] : ["factorActividad"]))
        .ToArray();
}
