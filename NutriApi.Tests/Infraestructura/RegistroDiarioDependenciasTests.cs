using Microsoft.Extensions.DependencyInjection;
using NutriApi.Services.RegistroDiario;

namespace NutriApi.Tests.Infraestructura;

public sealed class RegistroDiarioDependenciasTests
{
    [Fact]
    public async Task AmbasInterfacesCompartenUnaInstanciaSoloDentroDelMismoScope()
    {
        await using var factory = new ApiPruebasFactory();
        await using var primero = factory.Services.CreateAsyncScope();
        await using var segundo = factory.Services.CreateAsyncScope();

        Assert.NotSame(Resolver(primero.ServiceProvider), Resolver(segundo.ServiceProvider));
    }

    private static RegistroDiarioService Resolver(IServiceProvider servicios)
    {
        var registro = Assert.Single(servicios.GetServices<IRegistroDiarioService>());
        var seguimiento = Assert.Single(servicios.GetServices<ISeguimientoDiarioService>());
        var instancia = Assert.Single(servicios.GetServices<RegistroDiarioService>());
        Assert.Same(instancia, registro);
        Assert.Same(instancia, seguimiento);
        return instancia;
    }
}
