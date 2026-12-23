namespace NutriApi.Calculos.PlanificacionNutricional;

internal static class CalculadoraEnergetica
{
    private const int EdadMinimaAdulta = 18;
    private const int DecimalesSalida = 2;

    internal static ResultadoMasaLibreGrasa CalcularMasaLibreGrasa(decimal? pesoKg, decimal? porcentajeGrasa) =>
        PublicarMasaLibreGrasa(CalcularMasa(pesoKg, porcentajeGrasa));

    internal static ComparacionEnergetica Comparar(EntradaEnergetica entrada)
    {
        ArgumentNullException.ThrowIfNull(entrada);

        var peso = Positivo(DatoEnergetico.PesoKg, entrada.PesoKg);
        var altura = Positivo(DatoEnergetico.AlturaCm, entrada.AlturaCm);
        var sexo = new Requisito(DatoEnergetico.Sexo, entrada.Sexo.HasValue,
            entrada.Sexo is SexoEcuacionEnergetica.Masculino or SexoEcuacionEnergetica.Femenino);
        var edad = new Requisito(DatoEnergetico.EdadAnios, entrada.EdadAnios.HasValue, entrada.EdadAnios >= EdadMinimaAdulta);
        // Las ecuaciones sin edad pueden calcularse con el dato ausente. Una edad informada debe ser adulta.
        var edadOpcional = entrada.EdadAnios.HasValue ? edad : new Requisito(DatoEnergetico.EdadAnios, true, true);
        IReadOnlyList<AdvertenciaEnergetica> advertenciasEdad = entrada.EdadAnios.HasValue ? [] : [AdvertenciaEnergetica.EdadNoInformada];
        var grasa = RequisitoGrasa(entrada.PorcentajeGrasa);
        var masa = CalcularMasa(entrada.PesoKg, entrada.PorcentajeGrasa);
        var esMasculino = entrada.Sexo == SexoEcuacionEnergetica.Masculino;

        var mifflin = Evaluar(() => 10m * entrada.PesoKg!.Value + 6.25m * entrada.AlturaCm!.Value - 5m * entrada.EdadAnios!.Value
            + (esMasculino ? 5m : -161m), peso, altura, edad, sexo);
        var harrisBenedict = Evaluar(() => esMasculino
            ? 88.362m + 13.397m * entrada.PesoKg!.Value + 4.799m * entrada.AlturaCm!.Value - 5.677m * entrada.EdadAnios!.Value
            : 447.593m + 9.247m * entrada.PesoKg!.Value + 3.098m * entrada.AlturaCm!.Value - 4.330m * entrada.EdadAnios!.Value,
            peso, altura, edad, sexo);
        var cunningham = Evaluar(() => 500m + 22m * masa.Valor, peso, grasa, edadOpcional);
        var porPeso = Evaluar(() => entrada.PesoKg!.Value * entrada.KcalPorKgPeso!.Value,
            peso, Positivo(DatoEnergetico.KcalPorKgPeso, entrada.KcalPorKgPeso), edadOpcional);
        var porMasa = Evaluar(() => masa.Valor * entrada.KcalPorKgMasaLibreGrasa!.Value,
            peso, grasa, Positivo(DatoEnergetico.KcalPorKgMasaLibreGrasa, entrada.KcalPorKgMasaLibreGrasa), edadOpcional);

        return new ComparacionEnergetica(PublicarMasaLibreGrasa(masa), Array.AsReadOnly(new[]
        {
            PublicarConBase("mifflin-st-jeor", "Mifflin-St Jeor simplificada", "1990-simplificada",
                TipoEstimacionEnergetica.GastoEnReposo, mifflin, entrada.FactorActividad, []),
            PublicarConBase("harris-benedict-revisada", "Harris-Benedict revisada", "1984-roza-shizgal",
                TipoEstimacionEnergetica.GastoEnReposo, harrisBenedict, entrada.FactorActividad, []),
            PublicarConBase("cunningham", "Cunningham", "1980", TipoEstimacionEnergetica.GastoBasal,
                cunningham, entrada.FactorActividad, advertenciasEdad),
            PublicarDirecta("kcal-por-kg-peso", "Kcal por kg de peso corporal", porPeso, entrada.KcalPorKgPeso, entrada),
            PublicarDirecta("kcal-por-kg-masa-libre-grasa", "Kcal por kg de masa libre de grasa", porMasa,
                entrada.KcalPorKgMasaLibreGrasa, entrada)
        }));
    }

    private static Calculo CalcularMasa(decimal? pesoKg, decimal? porcentajeGrasa) =>
        Evaluar(() => pesoKg!.Value * (1m - porcentajeGrasa!.Value / 100m), Positivo(DatoEnergetico.PesoKg, pesoKg),
            RequisitoGrasa(porcentajeGrasa));

    private static ResultadoMasaLibreGrasa PublicarMasaLibreGrasa(Calculo masa)
    {
        var salida = Redondear(masa);
        return new ResultadoMasaLibreGrasa(salida.Valor, salida.Faltantes, salida.Invalidos, salida.Motivo);
    }

    private static ResultadoEstimacionEnergetica PublicarConBase(string id, string nombre, string version,
        TipoEstimacionEnergetica tipo, Calculo calculoBase, decimal? factor, IReadOnlyList<AdvertenciaEnergetica> advertencias)
    {
        var gastoBase = Redondear(calculoBase);
        var diarioExacto = calculoBase.Valor is decimal valorBase ? EstimarConActividad(valorBase, factor) : gastoBase;
        var diario = Redondear(diarioExacto);
        if (gastoBase.Motivo == MotivoIndisponibilidadEnergetica.ResultadoInferiorALaPrecision && diario.Valor.HasValue)
        {
            advertencias = [.. advertencias, AdvertenciaEnergetica.GastoBaseInferiorALaPrecision];
        }
        return new ResultadoEstimacionEnergetica(id, nombre, version, tipo, gastoBase.Valor,
            diario.Valor.HasValue ? factor : null, diario.Valor, null, gastoBase.Faltantes,
            diario.Invalidos, diario.Valor.HasValue ? null : gastoBase.Motivo, diario.Motivo, advertencias)
        {
            EstimacionDiariaSinRedondearKcal = diario.Valor.HasValue ? diarioExacto.Valor : null
        };
    }

    private static Calculo EstimarConActividad(decimal gastoBase, decimal? factor) => factor.HasValue
        ? Evaluar(() => gastoBase * factor.Value, Positivo(DatoEnergetico.FactorActividad, factor))
        : new Calculo(null, [], [], MotivoIndisponibilidadEnergetica.FactorActividadNoInformado);

    private static ResultadoEstimacionEnergetica PublicarDirecta(string id, string nombre, Calculo calculo, decimal? coeficiente,
        EntradaEnergetica entrada)
    {
        var advertencias = new List<AdvertenciaEnergetica> { AdvertenciaEnergetica.CoeficienteSegunCriterioProfesional };
        if (entrada.FactorActividad.HasValue)
        {
            advertencias.Add(AdvertenciaEnergetica.FactorActividadNoAplica);
        }
        if (!entrada.EdadAnios.HasValue)
        {
            advertencias.Add(AdvertenciaEnergetica.EdadNoInformada);
        }

        var diario = Redondear(calculo);
        return new ResultadoEstimacionEnergetica(id, nombre, "1", TipoEstimacionEnergetica.DirectaPorKilogramo, null, null,
            diario.Valor, diario.Valor.HasValue ? coeficiente : null, diario.Faltantes, diario.Invalidos, diario.Motivo, diario.Motivo,
            advertencias.AsReadOnly())
        {
            EstimacionDiariaSinRedondearKcal = diario.Valor.HasValue ? calculo.Valor : null
        };
    }

    private static Calculo Evaluar(Func<decimal?> formula, params Requisito[] requisitos)
    {
        var faltantes = requisitos.Where(r => !r.Informado).Select(r => r.Dato).ToArray();
        var invalidos = requisitos.Where(r => r.Informado && !r.Valido).Select(r => r.Dato).ToArray();
        if (invalidos.Length > 0 || faltantes.Length > 0)
        {
            var motivo = invalidos.Length > 0 ? MotivoIndisponibilidadEnergetica.DatosInvalidos : MotivoIndisponibilidadEnergetica.DatosFaltantes;
            return new Calculo(null, Array.AsReadOnly(faltantes), Array.AsReadOnly(invalidos), motivo);
        }

        try
        {
            var valor = formula();
            return valor is > 0m ? new Calculo(valor, [], [], null)
                : new Calculo(null, [], [], MotivoIndisponibilidadEnergetica.ResultadoNoPositivo);
        }
        catch (OverflowException)
        {
            return new Calculo(null, [], [], MotivoIndisponibilidadEnergetica.DesbordamientoDecimal);
        }
    }

    // Redondear solo al publicar kg o kcal. Los empates se alejan de cero y una salida positiva no se publica como cero.
    private static Calculo Redondear(Calculo calculo)
    {
        if (calculo.Valor is not decimal valor)
        {
            return calculo;
        }

        var redondeado = Math.Round(valor, DecimalesSalida, MidpointRounding.AwayFromZero);
        return redondeado > 0m ? calculo with { Valor = redondeado }
            : calculo with { Valor = null, Motivo = MotivoIndisponibilidadEnergetica.ResultadoInferiorALaPrecision };
    }

    private static Requisito Positivo(DatoEnergetico campo, decimal? valor) => new(campo, valor.HasValue, valor > 0m);
    private static Requisito RequisitoGrasa(decimal? grasa) => new(DatoEnergetico.PorcentajeGrasa, grasa.HasValue, grasa is > 0m and < 100m);

    private readonly record struct Requisito(DatoEnergetico Dato, bool Informado, bool Valido);
    private sealed record Calculo(decimal? Valor, IReadOnlyList<DatoEnergetico> Faltantes, IReadOnlyList<DatoEnergetico> Invalidos,
        MotivoIndisponibilidadEnergetica? Motivo);
}
