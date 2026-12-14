using NutriApi.Configuracion;

namespace NutriApi.Services.InteligenciaArtificial;

public enum EstadoReservaConsumoIA
{
    Aceptada = 0,

    SolicitudRepetida = 1,

    ConflictoIdempotencia = 2,

    GeneracionEnCurso = 3,

    LimiteAlcanzado = 4,

    NoDisponible = 5
}

public sealed record ReservaConsumoIA(
    EstadoReservaConsumoIA Estado,

    Guid? OperacionId = null
)
{
    public bool Aceptada =>
        Estado == EstadoReservaConsumoIA.Aceptada

        && OperacionId.HasValue;
}

public sealed record ContadoresConsumoIA(
    int DiarioNutricionista,

    int MensualNutricionista,

    int DiarioGlobal,

    int MensualGlobal,

    bool TieneGeneracionEnCurso
);

public static class PoliticaConsumoIA
{
    public static EstadoReservaConsumoIA Evaluar(
        ContadoresConsumoIA contadores,

        ControlConsumoIAOpciones opciones
    )
    {
        if (!opciones.EsValida())
        {
            return EstadoReservaConsumoIA.NoDisponible;
        }

        if (contadores.TieneGeneracionEnCurso)
        {
            return EstadoReservaConsumoIA.GeneracionEnCurso;
        }

        if (
            contadores.DiarioNutricionista
                >= opciones.LimiteDiarioNutricionista

            || contadores.MensualNutricionista
                >= opciones.LimiteMensualNutricionista

            || contadores.DiarioGlobal
                >= opciones.LimiteDiarioGlobal

            || contadores.MensualGlobal
                >= opciones.LimiteMensualGlobal
        )
        {
            return EstadoReservaConsumoIA.LimiteAlcanzado;
        }

        return EstadoReservaConsumoIA.Aceptada;
    }
}