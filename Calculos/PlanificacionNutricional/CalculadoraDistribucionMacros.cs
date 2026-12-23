using static NutriApi.Calculos.PlanificacionNutricional.CalculadoraMacronutrientes;
using static NutriApi.Calculos.PlanificacionNutricional.PrecisionPlanificacion;

namespace NutriApi.Calculos.PlanificacionNutricional;

internal static class CalculadoraDistribucionMacros
{
    private const int MaxComidas = NutriApi.Utilidades.LimitesEditorDieta.Comidas;
    private const int CantidadNutrientes = 4;
    private const int Calorias = (int)CampoDistribucionMacros.Calorias;
    private const int Proteinas = (int)CampoDistribucionMacros.Proteinas;
    private const int Carbohidratos = (int)CampoDistribucionMacros.Carbohidratos;
    private const int Grasas = (int)CampoDistribucionMacros.Grasas;

    internal static ResultadoDistribucionMacros Calcular(EntradaDistribucionMacros entrada)
    {
        ArgumentNullException.ThrowIfNull(entrada);

        var originales = entrada.ObjetivosDiarios ?? new ObjetivosDiariosDistribucionMacros();
        var errores = new List<ErrorDistribucionMacros>();
        var faltantes = new List<CampoDistribucionMacros>();
        var advertencias = new List<AdvertenciaDistribucionMacros>();
        var objetivos = ValidarObjetivos(originales, errores);
        var comidas = PrepararComidas(entrada, faltantes, errores);
        var conserva = new bool[CantidadNutrientes];
        var avances = new AvanceDistribucionPorcentual?[CantidadNutrientes];
        var restante = -1;

        if (comidas.Length > 0)
        {
            ValidarConfiguracion(entrada.Modalidad, comidas);
            restante = Distribuir(entrada, comidas, objetivos, conserva, avances, faltantes, errores);
        }

        var balances = new BalanceDistribucionMacros[CantidadNutrientes];
        for (var campo = Calorias; campo <= Grasas; campo++)
        {
            var valores = comidas.Select(c => c.Valores[campo]).ToArray();
            var exacto = conserva[campo] && valores.Length > 0 && valores.All(v => v.HasValue) ? objetivos[campo] : null;
            var publicados = PublicarValores(valores, exacto, restante, (CampoDistribucionMacros)campo, errores, advertencias);
            for (var i = 0; i < comidas.Length; i++)
            {
                comidas[i].Publicados[campo] = publicados[i];
                if (publicados[i] != Redondear(valores[i]))
                {
                    comidas[i].Advertencias.Add(AdvertenciaDistribucionMacros.AjusteDeRedondeo);
                }
            }
            balances[campo] = Balance(valores, publicados, objetivos[campo], exacto, (CampoDistribucionMacros)campo, errores, advertencias,
                completa: avances[campo] is null || conserva[campo]);
        }

        var energiaDiariaMacros = CalcularEnergia(objetivos, errores);
        var energiaComidas = comidas.Select(c => CalcularEnergia(c.Valores, c.Errores)).ToArray();
        var energiaCompletaPorComida = energiaComidas.Select(e => e.Total).ToArray();
        var macrosConservados = conserva.Skip(Proteinas).All(v => v);
        var porcentajesEnergeticosCompletos = entrada.Modalidad is not (ModalidadDistribucionMacros.PorcentajeGeneral
            or ModalidadDistribucionMacros.PorcentajesIndependientes) || macrosConservados;
        var conservaEnergia = macrosConservados && energiaCompletaPorComida.Length > 0
            && energiaCompletaPorComida.All(v => v.HasValue) ? energiaDiariaMacros.Total : null;
        var energiaVisible = PublicarValores(energiaCompletaPorComida, conservaEnergia, restante, CampoDistribucionMacros.Calorias, errores, advertencias);
        var energiaDerivada = Balance(energiaComidas.Select(e => e.Total ?? e.Subtotal).ToArray(),
            energiaComidas.Select((e, i) => energiaVisible[i] ?? Redondear(e.Subtotal)).ToArray(), objetivos[Calorias], conservaEnergia,
            CampoDistribucionMacros.Calorias, errores, advertencias,
            completa: porcentajesEnergeticosCompletos && energiaCompletaPorComida.All(e => e.HasValue));

        var diferenciaEnergiaDiaria = energiaDiariaMacros.Total - objetivos[Calorias];
        var resultadosComidas = comidas.Select((c, i) =>
            PublicarComida(c, entrada.Modalidad, objetivos, energiaComidas[i], energiaVisible[i], diferenciaEnergiaDiaria)).ToArray();
        var diferencias = balances.Append(energiaDerivada).ToArray();
        var estado = Estado(errores.Count > 0 || resultadosComidas.Any(c => c.Estado == EstadoDistribucionMacros.Invalida),
            faltantes.Count == 0 && resultadosComidas.Length > 0 && resultadosComidas.All(c => c.Estado != EstadoDistribucionMacros.Incompleta),
            diferencias.Any(b => b.Diferencia.HasValue), diferencias.Any(b => b.TieneDiferenciaReal));
        if (diferencias.Any(b => b.TieneDiferenciaReal) || diferenciaEnergiaDiaria is not (null or 0m))
        {
            advertencias.Add(AdvertenciaDistribucionMacros.DiferenciaRespectoAlObjetivo);
        }

        return new ResultadoDistribucionMacros(originales, Redondear(energiaDiariaMacros.Total), Redondear(diferenciaEnergiaDiaria),
            balances[Calorias], energiaDerivada, balances[Proteinas], balances[Carbohidratos], balances[Grasas],
            avances[Calorias], avances[Proteinas], avances[Carbohidratos], avances[Grasas], estado, Array.AsReadOnly(resultadosComidas),
            SoloLectura(faltantes.Concat(resultadosComidas.SelectMany(c => c.DatosFaltantes))), SoloLectura(errores), SoloLectura(advertencias));
    }

    private static decimal?[] ValidarObjetivos(ObjetivosDiariosDistribucionMacros originales, List<ErrorDistribucionMacros> errores)
    {
        decimal?[] objetivos = [originales.CaloriasKcal, originales.ProteinasG, originales.CarbohidratosG, originales.GrasasG];
        for (var campo = Calorias; campo <= Grasas; campo++)
        {
            if (objetivos[campo] < 0m)
            {
                errores.Add(new((CampoDistribucionMacros)campo, CodigoErrorDistribucionMacros.ValorNegativo));
                objetivos[campo] = null;
            }
        }
        return objetivos;
    }

    private static CalculoComida[] PrepararComidas(EntradaDistribucionMacros entrada, List<CampoDistribucionMacros> faltantes,
        List<ErrorDistribucionMacros> errores)
    {
        if (!Enum.IsDefined(entrada.Modalidad))
        {
            errores.Add(new(CampoDistribucionMacros.Modalidad, CodigoErrorDistribucionMacros.ModalidadDesconocida));
            return [];
        }
        if (entrada.Comidas is not { Count: > 0 } configuraciones)
        {
            faltantes.Add(CampoDistribucionMacros.Comidas);
            return [];
        }
        if (configuraciones.Count > MaxComidas)
        {
            errores.Add(new(CampoDistribucionMacros.Comidas, CodigoErrorDistribucionMacros.LimiteDeComidas));
            return [];
        }

        var comidas = configuraciones.Select((c, i) => new CalculoComida(c ?? new ConfiguracionDistribucionComida(null), i + 1)).ToArray();
        foreach (var grupo in comidas.GroupBy(c => c.Configuracion.Clave, StringComparer.Ordinal))
        {
            if (string.IsNullOrWhiteSpace(grupo.Key))
            {
                foreach (var comida in grupo)
                {
                    comida.Faltantes.Add(CampoDistribucionMacros.Clave);
                }
            }
            else if (grupo.Count() > 1)
            {
                foreach (var comida in grupo)
                {
                    comida.Errores.Add(new(CampoDistribucionMacros.Clave, CodigoErrorDistribucionMacros.ClaveDuplicada));
                }
            }
        }
        return comidas;
    }

    private static void ValidarConfiguracion(ModalidadDistribucionMacros modalidad, CalculoComida[] comidas)
    {
        foreach (var comida in comidas)
        {
            var c = comida.Configuracion;
            var admiteGramos = modalidad == ModalidadDistribucionMacros.GramosManuales
                || modalidad == ModalidadDistribucionMacros.ComidaRestante && !c.EsRestante;
            if (c.PorcentajeGeneral.HasValue && modalidad != ModalidadDistribucionMacros.PorcentajeGeneral
                || TieneValores(c.Porcentajes) && modalidad != ModalidadDistribucionMacros.PorcentajesIndependientes
                || TieneValores(c.Gramos) && !admiteGramos
                || c.EsRestante && modalidad != ModalidadDistribucionMacros.ComidaRestante)
            {
                comida.ParametrosIncompatibles = true;
                comida.Errores.Add(new(CampoDistribucionMacros.Modalidad, CodigoErrorDistribucionMacros.ParametroIncompatible));
            }
        }
    }

    private static int Distribuir(EntradaDistribucionMacros entrada, CalculoComida[] comidas, decimal?[] objetivos,
        bool[] conserva, AvanceDistribucionPorcentual?[] avances, List<CampoDistribucionMacros> faltantes, List<ErrorDistribucionMacros> errores)
    {
        switch (entrada.Modalidad)
        {
            case ModalidadDistribucionMacros.PorcentajeGeneral:
                var generales = comidas.Select(c => LeerValor(c, c.Configuracion.PorcentajeGeneral, CampoDistribucionMacros.PorcentajeGeneral, true)).ToArray();
                var (avance, completo) = RevisarPorcentajes(generales, CampoDistribucionMacros.PorcentajeGeneral, entrada.DeclaradaCompleta, errores);
                avances[Calorias] = avance;
                for (var campo = Calorias; campo <= Grasas; campo++)
                {
                    conserva[campo] = completo;
                    DistribuirPorcentajes(comidas, campo, objetivos[campo], generales, faltantes);
                }
                break;

            case ModalidadDistribucionMacros.PorcentajesIndependientes:
                for (var campo = Proteinas; campo <= Grasas; campo++)
                {
                    var porcentajes = comidas.Select(c => LeerValor(c, ValorMacro(c.Configuracion.Porcentajes, campo), (CampoDistribucionMacros)campo, true)).ToArray();
                    (avances[campo], conserva[campo]) = RevisarPorcentajes(porcentajes, (CampoDistribucionMacros)campo, entrada.DeclaradaCompleta, errores);
                    DistribuirPorcentajes(comidas, campo, objetivos[campo], porcentajes, faltantes);
                }
                break;

            case ModalidadDistribucionMacros.Equitativa:
                for (var campo = Calorias; campo <= Grasas; campo++)
                {
                    conserva[campo] = true;
                    RequerirObjetivo(campo, objetivos[campo], faltantes);
                    foreach (var comida in comidas.Where(c => !c.ParametrosIncompatibles))
                    {
                        comida.Valores[campo] = objetivos[campo] / comidas.Length;
                        comida.Porcentajes[campo] = 100m / comidas.Length;
                        if (campo != Calorias && objetivos[campo] is null) comida.Faltantes.Add((CampoDistribucionMacros)campo);
                    }
                }
                break;

            case ModalidadDistribucionMacros.GramosManuales:
                LeerGramos(comidas);
                break;

            case ModalidadDistribucionMacros.ComidaRestante:
                LeerGramos(comidas.Where(c => !c.Configuracion.EsRestante));
                return DistribuirRestante(comidas, objetivos, conserva, faltantes, errores);
        }
        return -1;
    }

    private static void DistribuirPorcentajes(CalculoComida[] comidas, int campo, decimal? objetivo, decimal?[] porcentajes,
        List<CampoDistribucionMacros> faltantes)
    {
        RequerirObjetivo(campo, objetivo, faltantes);
        for (var i = 0; i < comidas.Length; i++)
        {
            var porcentaje = porcentajes[i];
            comidas[i].Porcentajes[campo] = porcentaje;
            if (objetivo is decimal meta && porcentaje is decimal proporcion)
            {
                comidas[i].Valores[campo] = AplicarPorcentaje(meta, proporcion);
            }
            else if (campo != Calorias && objetivo is null)
            {
                comidas[i].Faltantes.Add((CampoDistribucionMacros)campo);
            }
        }
    }

    private static decimal AplicarPorcentaje(decimal valor, decimal proporcion) =>
        Indicador(() => valor * proporcion / 100m) ?? valor * (proporcion / 100m);

    private static void LeerGramos(IEnumerable<CalculoComida> comidas)
    {
        foreach (var comida in comidas)
        {
            for (var campo = Proteinas; campo <= Grasas; campo++)
            {
                comida.Valores[campo] = LeerValor(comida, ValorMacro(comida.Configuracion.Gramos, campo), (CampoDistribucionMacros)campo, false);
            }
        }
    }

    private static int DistribuirRestante(CalculoComida[] comidas, decimal?[] objetivos, bool[] conserva,
        List<CampoDistribucionMacros> faltantes, List<ErrorDistribucionMacros> errores)
    {
        var restantes = comidas.Where(c => c.Configuracion.EsRestante).ToArray();
        if (restantes.Length != 1)
        {
            if (restantes.Length == 0) faltantes.Add(CampoDistribucionMacros.ComidaRestante);
            else errores.Add(new(CampoDistribucionMacros.ComidaRestante, CodigoErrorDistribucionMacros.MultiplesComidasRestantes));
            return -1;
        }

        var restante = restantes[0];
        if (restante.ParametrosIncompatibles) return -1;

        var fijas = comidas.Where(c => c != restante).ToArray();
        for (var campo = Proteinas; campo <= Grasas; campo++)
        {
            RequerirObjetivo(campo, objetivos[campo], faltantes);
            if (objetivos[campo] is not decimal disponible || fijas.Any(c => c.Valores[campo] is null))
            {
                restante.Faltantes.Add((CampoDistribucionMacros)campo);
                continue;
            }

            foreach (var fija in fijas)
            {
                if (fija.Valores[campo]!.Value > disponible)
                {
                    restante.Errores.Add(new((CampoDistribucionMacros)campo, CodigoErrorDistribucionMacros.ObjetivoInsuficienteParaRestante));
                    disponible = -1m;
                    break;
                }
                disponible -= fija.Valores[campo]!.Value;
            }
            if (disponible < 0m) continue;
            restante.Valores[campo] = disponible;
            conserva[campo] = true;
        }
        return restante.Orden - 1;
    }

    private static (AvanceDistribucionPorcentual Avance, bool Completo) RevisarPorcentajes(decimal?[] porcentajes,
        CampoDistribucionMacros campo, bool declaradaCompleta, List<ErrorDistribucionMacros> errores)
    {
        var informados = porcentajes.OfType<decimal>().ToArray();
        var suma = informados.Sum();
        var todos = informados.Length == porcentajes.Length;
        if (suma > 100m) errores.Add(new(campo, CodigoErrorDistribucionMacros.PorcentajesExcedidos));
        else if (suma < 100m && (todos || declaradaCompleta)) errores.Add(new(campo, CodigoErrorDistribucionMacros.PorcentajesNoSuman100));
        return (new AvanceDistribucionPorcentual(informados.Length == 0 ? null : Redondear(suma), Redondear(Math.Max(0m, 100m - suma)),
            Redondear(Math.Max(0m, suma - 100m))), todos && suma == 100m);
    }

    private static decimal? LeerValor(CalculoComida comida, decimal? valor, CampoDistribucionMacros campo, bool porcentaje)
    {
        if (comida.ParametrosIncompatibles) return null;
        if (valor is null) comida.Faltantes.Add(campo);
        else if (valor < 0m || porcentaje && valor > 100m)
        {
            comida.Errores.Add(new(campo, porcentaje ? CodigoErrorDistribucionMacros.PorcentajeFueraDeRango : CodigoErrorDistribucionMacros.ValorNegativo));
        }
        else return valor;
        return null;
    }

    private static decimal?[] PublicarValores(decimal?[] valores, decimal? exacto, int restante, CampoDistribucionMacros campo,
        List<ErrorDistribucionMacros> errores, List<AdvertenciaDistribucionMacros> advertencias)
    {
        if (exacto is decimal objetivo)
        {
            var completos = valores.OfType<decimal>().ToArray();
            var conservados = restante >= 0
                ? RedondeoDistribucionMacros.ConservarEnRestante(objetivo, completos, restante)
                : RedondeoDistribucionMacros.ConservarPorMayorResto(objetivo, completos);
            if (conservados is not null) return conservados.Select(v => (decimal?)v).ToArray();
            // Con una comida restante, las asignaciones manuales quedan intactas aunque sus redondeos agoten la meta visible.
            if (restante >= 0) advertencias.Add(AdvertenciaDistribucionMacros.DiferenciaDePresentacion);
            else errores.Add(new(campo, CodigoErrorDistribucionMacros.ResiduoNoRepresentable));
        }
        return valores.Select(Redondear).ToArray();
    }

    private static BalanceDistribucionMacros Balance(decimal?[] valores, decimal?[] publicados, decimal? objetivo, decimal? exacto,
        CampoDistribucionMacros campo, List<ErrorDistribucionMacros> errores, List<AdvertenciaDistribucionMacros> advertencias,
        bool completa = true)
    {
        var asignados = valores.OfType<decimal>().ToArray();
        var cantidad = exacto ?? Sumar(asignados, campo, errores);
        var total = completa && valores.Length > 0 && asignados.Length == valores.Length ? cantidad : null;
        var diferencia = total - objetivo;
        var diferenciaPresentacion = cantidad.HasValue ? Indicador(() => publicados.OfType<decimal>().Sum()) - Redondear(cantidad) : null;
        if (diferenciaPresentacion is not (null or 0m)) advertencias.Add(AdvertenciaDistribucionMacros.DiferenciaDePresentacion);

        return new BalanceDistribucionMacros(Redondear(objetivo), Redondear(total), Redondear(total.HasValue ? null : cantidad), Redondear(diferencia),
            diferencia.HasValue ? Redondear(Math.Max(0m, -diferencia.Value)) : null,
            diferencia.HasValue ? Redondear(Math.Max(0m, diferencia.Value)) : null,
            PorcentajeVisible(cantidad, objetivo, advertencias), PorcentajeVisible(diferencia, objetivo, advertencias), Redondear(diferenciaPresentacion))
        {
            TieneDiferenciaReal = diferencia is not (null or 0m)
        };
    }

    private static EnergiaMacros CalcularEnergia(decimal?[] valores, List<ErrorDistribucionMacros> errores)
    {
        var aportes = new[]
        {
            EnergiaDeMacro(valores[Proteinas], KcalPorGramoProteina),
            EnergiaDeMacro(valores[Carbohidratos], KcalPorGramoCarbohidrato),
            EnergiaDeMacro(valores[Grasas], KcalPorGramoGrasa)
        }.OfType<decimal>().ToArray();
        if (aportes.Length < valores.Skip(Proteinas).Count(v => v.HasValue))
        {
            errores.Add(new(CampoDistribucionMacros.Calorias, CodigoErrorDistribucionMacros.DesbordamientoDecimal));
        }
        var energia = Sumar(aportes, CampoDistribucionMacros.Calorias, errores);
        return aportes.Length == 3 ? new EnergiaMacros(energia, null) : new EnergiaMacros(null, energia);
    }

    private static decimal? EnergiaDeMacro(decimal? gramos, decimal factor) =>
        gramos is decimal valor ? Indicador(() => valor * factor) : null;

    private static ResultadoDistribucionComida PublicarComida(CalculoComida comida, ModalidadDistribucionMacros modalidad,
        decimal?[] objetivos, EnergiaMacros energia, decimal? energiaVisible, decimal? diferenciaEnergiaDiaria)
    {
        var diferencia = energia.Total - comida.Valores[Calorias];
        // Las modalidades proporcionales aplican la misma fracción a ambas referencias de energía.
        if (diferencia.HasValue && diferenciaEnergiaDiaria is decimal diferenciaDiaria && comida.Porcentajes[Calorias] is decimal porcentaje)
        {
            diferencia = AplicarPorcentaje(diferenciaDiaria, porcentaje);
        }
        var diferenciaReal = diferencia is not (null or 0m);
        if (diferenciaReal) comida.Advertencias.Add(AdvertenciaDistribucionMacros.DiferenciaRespectoAlObjetivo);
        if (energiaVisible != Redondear(energia.Total)) comida.Advertencias.Add(AdvertenciaDistribucionMacros.AjusteDeRedondeo);
        var estado = Estado(comida.Errores.Count > 0, comida.Faltantes.Count == 0 && energia.Total.HasValue,
            diferencia.HasValue, diferenciaReal);
        decimal? Proporcion(int campo) => Redondear(comida.Porcentajes[campo])
            ?? PorcentajeVisible(comida.Valores[campo], objetivos[campo], comida.Advertencias);
        var porcentajes = new ValoresMacros(Proporcion(Proteinas), Proporcion(Carbohidratos), Proporcion(Grasas));
        var automatico = modalidad is not (ModalidadDistribucionMacros.GramosManuales or ModalidadDistribucionMacros.ComidaRestante)
            || modalidad == ModalidadDistribucionMacros.ComidaRestante && comida.Configuracion.EsRestante;

        return new ResultadoDistribucionComida(comida.Configuracion.Clave, comida.Orden, modalidad,
            modalidad is ModalidadDistribucionMacros.PorcentajeGeneral or ModalidadDistribucionMacros.Equitativa
                ? Redondear(comida.Porcentajes[Calorias]) : null,
            porcentajes, comida.Publicados[Calorias], energiaVisible, Redondear(energia.Subtotal),
            new ValoresMacros(comida.Publicados[Proteinas], comida.Publicados[Carbohidratos], comida.Publicados[Grasas]),
            Redondear(diferencia), automatico && comida.Valores.Any(v => v.HasValue), estado,
            SoloLectura(comida.Faltantes), SoloLectura(comida.Errores), SoloLectura(comida.Advertencias));
    }

    private static decimal? Sumar(decimal[] asignados, CampoDistribucionMacros campo, List<ErrorDistribucionMacros> errores)
    {
        if (asignados.Length == 0) return null;
        var suma = Indicador(() => asignados.Sum());
        if (suma is null) errores.Add(new(campo, CodigoErrorDistribucionMacros.DesbordamientoDecimal));
        return suma;
    }

    private static decimal? PorcentajeVisible(decimal? numerador, decimal? referencia, List<AdvertenciaDistribucionMacros> advertencias)
    {
        if (!numerador.HasValue || referencia is not > 0m) return null;
        var porcentaje = Porcentaje(numerador.Value, referencia.Value);
        if (!porcentaje.HasValue) advertencias.Add(AdvertenciaDistribucionMacros.IndicadorFueraDeRangoDecimal);
        return Redondear(porcentaje);
    }

    private static EstadoDistribucionMacros Estado(bool invalida, bool completa, bool tieneReferencias, bool difiere)
    {
        if (invalida) return EstadoDistribucionMacros.Invalida;
        if (!completa) return EstadoDistribucionMacros.Incompleta;
        if (!tieneReferencias) return EstadoDistribucionMacros.CompletaSinReferencias;
        return difiere ? EstadoDistribucionMacros.CompletaConDiferencias : EstadoDistribucionMacros.CompletaEquilibrada;
    }

    private static void RequerirObjetivo(int campo, decimal? objetivo, List<CampoDistribucionMacros> faltantes)
    {
        if (campo != Calorias && objetivo is null) faltantes.Add((CampoDistribucionMacros)campo);
    }

    private static decimal? ValorMacro(ValoresMacros? valores, int campo) => campo switch
    {
        Proteinas => valores?.Proteinas,
        Carbohidratos => valores?.Carbohidratos,
        Grasas => valores?.Grasas,
        _ => null
    };

    private static bool TieneValores(ValoresMacros? valores) => valores?.Proteinas is not null
        || valores?.Carbohidratos is not null || valores?.Grasas is not null;

    private static IReadOnlyList<T> SoloLectura<T>(IEnumerable<T> elementos) => Array.AsReadOnly(elementos.Distinct().ToArray());

    private sealed record EnergiaMacros(decimal? Total, decimal? Subtotal);

    private sealed class CalculoComida(ConfiguracionDistribucionComida configuracion, int orden)
    {
        internal ConfiguracionDistribucionComida Configuracion { get; } = configuracion;
        internal int Orden { get; } = orden;
        internal bool ParametrosIncompatibles { get; set; }
        internal decimal?[] Valores { get; } = new decimal?[CantidadNutrientes];
        internal decimal?[] Publicados { get; } = new decimal?[CantidadNutrientes];
        internal decimal?[] Porcentajes { get; } = new decimal?[CantidadNutrientes];
        internal List<CampoDistribucionMacros> Faltantes { get; } = [];
        internal List<ErrorDistribucionMacros> Errores { get; } = [];
        internal List<AdvertenciaDistribucionMacros> Advertencias { get; } = [];
    }
}
