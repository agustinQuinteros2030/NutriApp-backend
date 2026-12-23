using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using NutriApi.Configuracion;

namespace NutriApi.Tests.Infraestructura;

public class DiagnosticosSegurosTests
{
    private const string Marca = "dato-privado-642@example.invalid";

    [Fact]
    public void PostgreSql_NoIncluyeParametrosNiDetalleInclusoSiLaCadenaLosHabilita()
    {
        var cadena = PoolPostgreSql.PrepararConexion(
            "Host=localhost;Database=prueba;Include Error Detail=true;Log Parameters=true");
        var opciones = new NpgsqlConnectionStringBuilder(cadena);
        Assert.False(opciones.IncludeErrorDetail);
        Assert.False(opciones.LogParameters);
    }

    [Fact]
    public async Task ErrorHttp_ConservaDiagnosticoSinContenidoPrivado()
    {
        var captura = new Captura();
        await using var factory = new ApiPruebasFactory
        {
            ConfigurarServiciosDePrueba = servicios =>
            {
                servicios.AddSingleton<ILoggerProvider>(captura);
                servicios.Configure<MvcOptions>(o => o.Filters.Add(new FalloPrueba()));
            }
        };
        using var cliente = factory.CreateClient();
        using var solicitud = new HttpRequestMessage(HttpMethod.Post,
            $"https://localhost/api/auth/login?dato={Marca}");
        solicitud.Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");
        using var respuesta = await cliente.SendAsync(solicitud);
        Assert.Equal(HttpStatusCode.InternalServerError, respuesta.StatusCode);
        Assert.DoesNotContain(Marca, await respuesta.Content.ReadAsStringAsync());
        Assert.Contains(captura.Lineas, l => l.Contains("Error HTTP 500") && l.Contains("InvalidOperationException"));
        Assert.DoesNotContain(captura.Lineas, l => l.Contains(Marca));
    }

    private sealed class FalloPrueba : IResourceFilter
    {
        public void OnResourceExecuting(ResourceExecutingContext context) =>
            throw new InvalidOperationException(Marca, new Exception(Marca));

        public void OnResourceExecuted(ResourceExecutedContext context) { }
    }

    private sealed class Captura : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Lineas { get; } = new();
        public ILogger CreateLogger(string categoryName) => this;
        public void Dispose() { }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error,
            Func<TState, Exception?, string> formato)
        {
            Lineas.Enqueue(formato(state, error));
            if (error is not null) Lineas.Enqueue(error.ToString());
            if (state is IEnumerable<KeyValuePair<string, object?>> campos)
                foreach (var campo in campos) Lineas.Enqueue(campo.Value?.ToString() ?? "");
        }
    }
}
