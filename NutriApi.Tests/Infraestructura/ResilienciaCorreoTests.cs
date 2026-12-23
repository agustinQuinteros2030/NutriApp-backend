using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NutriApi.DTOs.ConfirmacionEmail;
using NutriApi.Services.ConfirmacionEmail;
using NutriApi.Services.RecuperacionPassword;

namespace NutriApi.Tests.Infraestructura;

public class ResilienciaCorreoTests
{
    [Fact]
    public async Task Confirmacion_DeduplicaPendientesYContinuaTrasFalloSinReenviar()
    {
        var cola = new ColaConfirmacionEmail(NullLogger<ColaConfirmacionEmail>.Instance);
        cola.Encolar(1);
        cola.Encolar(1);
        cola.Encolar(2);
        var prueba = new ConfirmacionPrueba();
        await using var servicios = new ServiceCollection()
            .AddSingleton<IConfirmacionEmailService>(prueba)
            .BuildServiceProvider();
        using var worker = new ConfirmacionEmailWorker(
            cola, servicios.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<ConfirmacionEmailWorker>.Instance);
        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await worker.StartAsync(limite.Token);
        try
        {
            await prueba.SegundoEnProceso.Task.WaitAsync(limite.Token);
        }
        finally
        {
            await worker.StopAsync(limite.Token);
        }
        Assert.Equal(new[] { 1, 2 }, prueba.Intentos.ToArray());
        Assert.True(prueba.TokenSegundo.IsCancellationRequested);
        Assert.True(worker.ExecuteTask!.IsCompletedSuccessfully);
    }

    [Fact]
    public void Recuperacion_ConservaUnSoloPendientePorCorreoYRespetaElLimiteLocal()
    {
        var cola = new ColaRecuperacionPassword();
        Assert.True(cola.IntentarEncolar("persona@example.invalid"));
        Assert.False(cola.IntentarEncolar("PERSONA@example.invalid"));
        for (int i = 1; i < 30; i++)
            Assert.True(cola.IntentarEncolar($"prueba{i}@example.invalid"));
        Assert.False(cola.IntentarEncolar("extra@example.invalid"));
    }

    private sealed class ConfirmacionPrueba : IConfirmacionEmailService
    {
        public ConcurrentQueue<int> Intentos { get; } = new();
        public TaskCompletionSource SegundoEnProceso { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public CancellationToken TokenSegundo { get; private set; }

        public async Task<ResultadoConfirmacionEmail> SolicitarAsync(int usuarioId, CancellationToken token)
        {
            Intentos.Enqueue(usuarioId);
            if (usuarioId == 1) throw new HttpRequestException("Fallo simulado");
            TokenSegundo = token;
            SegundoEnProceso.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return ResultadoConfirmacionEmail.Aceptado;
        }

        public Task<EstadoConfirmacionEmailDto?> ObtenerEstadoAsync(int usuarioId) =>
            throw new NotSupportedException();
        public Task<ResultadoConfirmacionEmail> ConfirmarAsync(int usuarioId, string token) =>
            throw new NotSupportedException();
    }
}
