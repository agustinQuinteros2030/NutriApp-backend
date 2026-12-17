using NutriApi.DTOs.RegistroDiario;

namespace NutriApi.Services.RegistroDiario;

internal static class PesoRegistrado
{
    internal const string OrigenRegistroDiario = "RegistroDiario";
    internal const string OrigenSeguimientoSemanal = "SeguimientoSemanal";

    internal static PesoDiarioDto[] CombinarPesosPorFecha(
        IEnumerable<PesoDiarioDto> diarios,
        IEnumerable<PesoDiarioDto> semanalesDelMasRecienteAlMasAntiguo
    ) => diarios.Concat(semanalesDelMasRecienteAlMasAntiguo).DistinctBy(p => p.Fecha).OrderBy(p => p.Fecha).ToArray();
}
