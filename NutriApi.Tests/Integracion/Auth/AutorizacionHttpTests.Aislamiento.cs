using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums.Notificaciones;
using NutriApp.Models.Mensajes;
using NutriApp.Models.Notificaciones;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Theory]
    [InlineData("")]
    [InlineData("/mensajes")]
    [InlineData("/turnos")]
    [InlineData("/cuotas")]
    [InlineData("/pagos")]
    [InlineData("/pagos/estado")]
    public async Task Aislamiento_ConsultaProfesionalExigeRolYPertenencia(string recurso)
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var anonimo = CrearCliente(factory);
        using var profesional = CrearCliente(factory, e.TokenNutricionista);
        using var paciente = CrearCliente(factory, e.TokenPaciente);
        var propia = $"/api/pacientes/{e.PacienteId}{recurso}";
        var ajena = $"/api/pacientes/{e.PacienteAjenoId}{recurso}";

        await VerificarAccesoAsync(anonimo, propia, HttpStatusCode.Unauthorized);
        await VerificarAccesoAsync(paciente, propia, HttpStatusCode.Forbidden);
        await VerificarAccesoAsync(profesional, propia, HttpStatusCode.OK);
        await VerificarAccesoAsync(profesional, ajena, HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData("/api/paciente/mensajes", HttpStatusCode.OK)]
    [InlineData("/api/paciente/mis-turnos", HttpStatusCode.OK)]
    [InlineData("/api/paciente/proximo-turno", HttpStatusCode.NoContent)]
    public async Task Aislamiento_PortalExigeRolPaciente(string ruta, HttpStatusCode sinDatos)
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var anonimo = CrearCliente(factory);
        using var profesional = CrearCliente(factory, e.TokenNutricionista);
        using var paciente = CrearCliente(factory, e.TokenPaciente);

        await VerificarAccesoAsync(anonimo, ruta, HttpStatusCode.Unauthorized);
        await VerificarAccesoAsync(profesional, ruta, HttpStatusCode.Forbidden);
        await VerificarAccesoAsync(paciente, ruta, sinDatos);
    }

    [Fact]
    public async Task Aislamiento_CuotaDebeCorresponderAlPacienteDeLaRuta()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var cuotas = await db.CuotasPacientes.ToDictionaryAsync(c => c.PacienteId, c => c.Id);
        var ruta = $"/api/pacientes/{e.PacienteId}/cuotas/";
        await VerificarAccesoAsync(cliente, ruta + cuotas[e.PacienteId], HttpStatusCode.OK);
        await VerificarAccesoAsync(cliente, ruta + cuotas[e.OtroPacientePropioId], HttpStatusCode.NotFound);
        await VerificarAccesoAsync(cliente, ruta + cuotas[e.PacienteAjenoId], HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Aislamiento_MensajesYTurnosDelPortalSeLimitanAlPacienteAutenticado()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, e.TokenPaciente);
        using var profesional = CrearCliente(factory, e.TokenNutricionista);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var fecha = DateTime.UtcNow.AddDays(1);
        // El turno más cercano de la agenda pertenece al otro paciente.
        foreach (var id in new[] { e.OtroPacientePropioId, e.PacienteId })
        {
            db.MensajesPacientes.Add(new MensajePaciente
            {
                PacienteId = id, NutricionistaId = e.NutricionistaId,
                Titulo = "Mensaje privado", Contenido = $"Contenido {id}"
            });
            db.Turnos.Add(new Turno
            {
                PacienteId = id, FechaHora = fecha, Estado = EstadoTurno.Programado,
                Modalidad = ModalidadTurno.Presencial
            });
            fecha = fecha.AddHours(1);
        }
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        foreach (var recurso in new[] { "mensajes", "mis-turnos" })
        {
            using var respuesta = await cliente.GetAsync(
                $"/api/paciente/{recurso}?pacienteId={e.OtroPacientePropioId}");
            Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
            var fila = Assert.Single((await LeerJsonAsync(respuesta)).EnumerateArray());
            Assert.Equal(e.PacienteId, fila.GetProperty("pacienteId").GetInt32());
        }

        var turnoPropio = await db.Turnos.Where(t => t.PacienteId == e.PacienteId)
            .Select(t => t.Id).SingleAsync();
        using var proximo = await cliente.GetAsync("/api/paciente/proximo-turno");
        Assert.Equal(HttpStatusCode.OK, proximo.StatusCode);
        Assert.Equal(turnoPropio, (await LeerJsonAsync(proximo)).GetProperty("id").GetInt32());

        var ajeno = await db.MensajesPacientes.AsNoTracking()
            .SingleAsync(m => m.PacienteId == e.OtroPacientePropioId);
        var ruta = $"/api/paciente/mensajes/{ajeno.Id}";
        await VerificarAccesoAsync(cliente, ruta, HttpStatusCode.NotFound);
        using var lectura = await cliente.PutAsync($"{ruta}/leer", null);
        Assert.Equal(HttpStatusCode.NotFound, lectura.StatusCode);
        using var baja = await profesional.DeleteAsync($"/api/pacientes/{e.PacienteId}/mensajes/{ajeno.Id}");
        Assert.Equal(HttpStatusCode.NotFound, baja.StatusCode);
        var intacto = await db.MensajesPacientes.AsNoTracking().SingleAsync(m => m.Id == ajeno.Id);
        Assert.False(intacto.Leido);
        Assert.Null(intacto.FechaLectura);
        Assert.Equal(ajeno.Contenido, intacto.Contenido);
    }

    [Fact]
    public async Task Aislamiento_NotificacionesCompartidasPorRolRespetanDestinatario()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var paciente = CrearCliente(factory, e.TokenPaciente);
        using var profesional = CrearCliente(factory, e.TokenNutricionista);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        foreach (var id in new[] { e.PacienteId, e.NutricionistaId, e.PacienteAjenoId })
            db.Notificaciones.Add(new Notificacion
            {
                UsuarioId = id, Tipo = TipoNotificacion.PlanActualizado,
                Titulo = "Aviso", Mensaje = $"Aviso privado {id}"
            });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var ids = await db.Notificaciones.ToDictionaryAsync(n => n.UsuarioId, n => n.Id);
        const string ruta = "/api/notificaciones";
        foreach (var (cliente, id) in new[] { (paciente, e.PacienteId), (profesional, e.NutricionistaId) })
        {
            using var lista = await cliente.GetAsync(ruta);
            Assert.Equal(HttpStatusCode.OK, lista.StatusCode);
            var aviso = Assert.Single((await LeerJsonAsync(lista)).EnumerateArray());
            Assert.Equal(ids[id], aviso.GetProperty("id").GetInt32());
            using var ajena = await cliente.PutAsync($"{ruta}/{ids[e.PacienteAjenoId]}/leer", null);
            Assert.Equal(HttpStatusCode.NotFound, ajena.StatusCode);
        }
        using var propia = await paciente.PutAsync($"{ruta}/{ids[e.PacienteId]}/leer", null);
        Assert.Equal(HttpStatusCode.OK, propia.StatusCode);
        var leidas = await db.Notificaciones.Where(n => n.Leida).Select(n => n.UsuarioId).ToListAsync();
        Assert.Equal(e.PacienteId, Assert.Single(leidas));
    }

    private static async Task VerificarAccesoAsync(HttpClient cliente, string ruta, HttpStatusCode esperado)
    {
        using var respuesta = await cliente.GetAsync(ruta);
        Assert.Equal(esperado, respuesta.StatusCode);
    }
}
