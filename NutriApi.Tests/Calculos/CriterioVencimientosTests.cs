using NutriApi.Configuracion;
using Xunit;

namespace NutriApi.Tests.Calculos;

public class CriterioVencimientosTests
{
    [Theory]
    [InlineData(-10, true, false, 0, 10)]
    [InlineData(-1, true, false, 0, 1)]
    [InlineData(0, false, true, 0, 0)]
    [InlineData(1, false, false, 1, 0)]
    [InlineData(3, false, false, 3, 0)]
    [InlineData(7, false, false, 7, 0)]
    [InlineData(30, false, false, 30, 0)]
    public void Vencimiento_CalculaEstadoCorrectamente(
        int diferencia,
        bool vencido,
        bool venceHoy,
        int diasParaVencer,
        int diasVencido
    )
    {
        var hoy = new DateOnly(2026, 12, 7);

        var vencimiento = hoy.AddDays(diferencia);

        Assert.Equal(
            diferencia,
            CriterioVencimientos.DiferenciaDias(vencimiento, hoy)
        );

        Assert.Equal(
            vencido,
            CriterioVencimientos.EstaVencido(vencimiento, hoy)
        );

        Assert.Equal(
            venceHoy,
            CriterioVencimientos.VenceHoy(vencimiento, hoy)
        );

        Assert.Equal(
            diasParaVencer,
            CriterioVencimientos.DiasParaVencer(vencimiento, hoy)
        );

        Assert.Equal(
            diasVencido,
            CriterioVencimientos.DiasVencido(vencimiento, hoy)
        );
    }

    [Theory]
    [InlineData(0, 6, 21)]
    [InlineData(2, 6, 23)]
    [InlineData(3, 7, 0)]
    [InlineData(12, 7, 9)]
    public void FechaLocal_RespetaZonaHorariaArgentina(
        int horaUtc,
        int diaEsperado,
        int horaEsperada
    )
    {
        var fechaUtc = new DateTime(
            2026,
            12,
            7,
            horaUtc,
            0,
            0,
            DateTimeKind.Utc
        );

        var fechaLocal =
            CriterioVencimientos.ConvertirFechaLocal(fechaUtc);

        Assert.Equal(diaEsperado, fechaLocal.Day);
        Assert.Equal(horaEsperada, fechaLocal.Hour);
    }

    [Fact]
    public void Vencimiento_CambioDeAnio_CalculaCorrectamente()
    {
        var hoy = new DateOnly(2026, 12, 31);

        var vencimiento = new DateOnly(2027, 1, 1);

        Assert.Equal(
            1,
            CriterioVencimientos.DiasParaVencer(vencimiento, hoy)
        );

        Assert.False(
            CriterioVencimientos.EstaVencido(vencimiento, hoy)
        );
    }
}