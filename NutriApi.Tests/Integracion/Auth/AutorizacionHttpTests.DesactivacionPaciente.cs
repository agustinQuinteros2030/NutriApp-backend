using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.DTOs.Pacientes;
using NutriApi.Tests.Infraestructura;
using NutriApp.Data;
using NutriApp.Enums.Notificaciones;

namespace NutriApi.Tests.Integracion.Auth;

public partial class AutorizacionHttpTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DesactivacionPaciente_RespetaEleccionYConservaHistorial(bool? cancelar)
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var cliente = CrearCliente(factory, e.TokenNutricionista);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var ruta = $"/api/pacientes/{e.PacienteId}";
        var sinTurnos = await cliente.GetFromJsonAsync<ImpactoDesactivacionPacienteDto>($"{ruta}/impacto-desactivacion");
        Assert.Equal(0, sinTurnos!.TurnosFuturosProgramados);
        Assert.Null(sinTurnos.ProximoTurno);
        var fecha = DateTime.UtcNow.AddDays(1);
        Turno TurnoDe(int paciente, int dias, EstadoTurno estado = EstadoTurno.Programado) =>
            new() { PacienteId = paciente, FechaHora = fecha.AddDays(dias), Estado = estado, Modalidad = ModalidadTurno.Presencial };
        var primero = TurnoDe(e.PacienteId, 0);
        var segundo = TurnoDe(e.PacienteId, 1);
        var pasado = TurnoDe(e.PacienteId, -2);
        var realizado = TurnoDe(e.PacienteId, 2, EstadoTurno.Realizado);
        var cancelado = TurnoDe(e.PacienteId, 3, EstadoTurno.Cancelado);
        var otro = TurnoDe(e.OtroPacientePropioId, 4);
        db.Turnos.AddRange(primero, segundo, pasado, realizado, cancelado, otro);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var impacto = await cliente.GetFromJsonAsync<ImpactoDesactivacionPacienteDto>($"{ruta}/impacto-desactivacion");
        Assert.True(impacto!.Activo);
        Assert.Equal(2, impacto.TurnosFuturosProgramados);
        Assert.Equal(fecha, impacto.ProximoTurno);

        using var respuesta = cancelar.HasValue
            ? await cliente.PatchAsJsonAsync($"{ruta}/desactivar", new { cancelarTurnosFuturos = cancelar.Value })
            : await cliente.PatchAsync($"{ruta}/desactivar", null);
        respuesta.EnsureSuccessStatusCode();
        Assert.True(await respuesta.Content.ReadFromJsonAsync<bool>());
        var cuenta = await db.Pacientes.AsNoTracking().SingleAsync(p => p.Id == e.PacienteId);
        Assert.False(cuenta.Activo);
        Assert.NotEqual(e.SecurityStamp, cuenta.SecurityStamp);
        using var repetir = await cliente.PatchAsJsonAsync($"{ruta}/desactivar", new { cancelarTurnosFuturos = true });
        repetir.EnsureSuccessStatusCode();
        using var reactivar = await cliente.PatchAsync($"{ruta}/activar", null);
        reactivar.EnsureSuccessStatusCode();
        var turnos = await db.Turnos.AsNoTracking().ToDictionaryAsync(t => t.Id);
        var esperado = cancelar == true ? EstadoTurno.Cancelado : EstadoTurno.Programado;
        Assert.Equal(esperado, turnos[primero.Id].Estado);
        Assert.Equal(esperado, turnos[segundo.Id].Estado);
        Assert.Equal(EstadoTurno.Programado, turnos[pasado.Id].Estado);
        Assert.Equal(EstadoTurno.Programado, turnos[otro.Id].Estado);
        Assert.Equal(EstadoTurno.Realizado, turnos[realizado.Id].Estado);
        Assert.Equal(EstadoTurno.Cancelado, turnos[cancelado.Id].Estado);
        Assert.Null(turnos[cancelado.Id].FechaActualizacion);
        var avisos = await db.Notificaciones.Where(n => n.Tipo == TipoNotificacion.TurnoCancelado)
            .OrderBy(n => n.RecursoId).Select(n => n.RecursoId).ToArrayAsync();
        Assert.Equal(cancelar == true ? new int?[] { primero.Id, segundo.Id } : Array.Empty<int?>(), avisos);
    }

    [Fact]
    public async Task DesactivacionPaciente_ProtegeConsultaYCambio()
    {
        await using var factory = new ApiPruebasFactory();
        var e = await CrearEscenarioAsync(factory);
        using var profesional = CrearCliente(factory, e.TokenNutricionista);
        using var paciente = CrearCliente(factory, e.TokenPaciente);
        var ruta = $"/api/pacientes/{e.PacienteAjenoId}";
        var dto = new { cancelarTurnosFuturos = true };
        Assert.Equal(HttpStatusCode.NotFound, (await profesional.GetAsync($"{ruta}/impacto-desactivacion")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await profesional.PatchAsJsonAsync($"{ruta}/desactivar", dto)).StatusCode);
        ruta = $"/api/pacientes/{e.PacienteId}";
        Assert.Equal(HttpStatusCode.Forbidden, (await paciente.GetAsync($"{ruta}/impacto-desactivacion")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await paciente.PatchAsJsonAsync($"{ruta}/desactivar", dto)).StatusCode);
        using var invalida = await profesional.PatchAsJsonAsync($"{ruta}/desactivar", new { cancelarTurnosFuturos = "sí" });
        Assert.Equal(HttpStatusCode.BadRequest, invalida.StatusCode);
    }
}
