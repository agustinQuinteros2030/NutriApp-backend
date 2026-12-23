using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.DTOs.Notificaciones;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums.Notificaciones;
using NutriApp.Models.Notificaciones;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Fact]
    public async Task PaginacionOpcional_ConservaListaCompletaYDesempataPorId()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var fecha = DateTime.UtcNow;
        var filas = Enumerable.Range(1, 23).Select(i => new Notificacion
        {
            UsuarioId = e.NutricionistaId, Tipo = TipoNotificacion.PlanActualizado,
            FechaCreacion = fecha, Titulo = $"Aviso {i}", Mensaje = "Prueba"
        }).ToArray();
        db.Notificaciones.AddRange(filas);
        await db.SaveChangesAsync();

        const string ruta = "/api/notificaciones";
        var todas = await cliente.GetFromJsonAsync<NotificacionDto[]>(ruta);
        Assert.Equal(23, todas!.Length);
        var ids = filas.Select(n => n.Id).Order().ToArray();
        var segunda = await cliente.GetFromJsonAsync<NotificacionDto[]>(ruta + "?pagina=2");
        Assert.Equal(ids.Skip(20), segunda!.Select(n => n.Id));
        var corta = await cliente.GetFromJsonAsync<NotificacionDto[]>(ruta + "?tamanoPagina=3");
        Assert.Equal(ids.Take(3), corta!.Select(n => n.Id));
        foreach (var filtro in new[] { "pagina=0", "tamanoPagina=101", "pagina=2147483647" })
        {
            using var respuesta = await cliente.GetAsync($"{ruta}?{filtro}");
            Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        }
    }
}
