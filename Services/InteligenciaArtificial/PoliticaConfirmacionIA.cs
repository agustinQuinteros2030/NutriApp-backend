using NutriApp.Models.InteligenciaArtificial;

namespace NutriApi.Services.InteligenciaArtificial;

public enum EstadoConfirmacionIA
{
    Nueva = 0,

    Repetida = 1,

    NoEncontrada = 2,

    Conflicto = 3
}

public sealed record DecisionConfirmacionIA(
    EstadoConfirmacionIA Estado,

    int? DietaId = null
);

public static class PoliticaConfirmacionIA
{
    public static DecisionConfirmacionIA Evaluar(
        OperacionGeneracionIA? operacion,

        int nutricionistaId,

        int pacienteId,

        string hashPropuesta
    )
    {
        // ======================================
        // OWNERSHIP
        // ======================================

        if (operacion is null

            || operacion.NutricionistaId
                != nutricionistaId

            || operacion.PacienteId
                != pacienteId)
        {
            return new DecisionConfirmacionIA(
                EstadoConfirmacionIA.NoEncontrada
            );
        }

        // ======================================
        // GENERACION COMPLETADA
        // ======================================

        if (operacion.Estado
                != EstadoOperacionGeneracionIA.Completada

            || !HuellaConfirmacionIA.EsValida(
                operacion.HashPropuesta)

            || !HuellaConfirmacionIA.EsValida(
                operacion.HashCatalogo)

            || !HuellaConfirmacionIA.EsValida(
                hashPropuesta))
        {
            return new DecisionConfirmacionIA(
                EstadoConfirmacionIA.Conflicto
            );
        }

        // ======================================
        // INTEGRIDAD DEL CONTENIDO
        // ======================================

        if (!string.Equals(
            operacion.HashPropuesta,

            hashPropuesta,

            StringComparison.Ordinal))
        {
            return new DecisionConfirmacionIA(
                EstadoConfirmacionIA.Conflicto
            );
        }

        // ======================================
        // IDEMPOTENCIA
        // ======================================

        if (operacion.DietaConfirmadaId.HasValue)
        {
            return new DecisionConfirmacionIA(
                EstadoConfirmacionIA.Repetida,

                operacion.DietaConfirmadaId.Value
            );
        }

        return new DecisionConfirmacionIA(
            EstadoConfirmacionIA.Nueva
        );
    }
}
