using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using NutriApi.Tests.Infraestructura;

namespace NutriApi.Tests.Integracion.Auth;

public sealed class ProxyRenderTests
{
    private const string Entrada = "192.0.2.10";
    private const string Cliente = "203.0.113.12";

    [Theory]
    [InlineData(Entrada, Cliente, 1, Cliente, "https")]
    [InlineData("::ffff:192.0.2.10", Cliente, 1, Cliente, "https")]
    [InlineData(Entrada, "192.0.2.77, 203.0.113.12", 2, Cliente, "https")]
    [InlineData(Entrada, "203.0.113.12, 198.51.100.4", 2, Cliente, "https")]
    [InlineData(Entrada, "203.0.113.12, 198.51.100.4", 1, "198.51.100.4", "https")]
    [InlineData("192.0.2.11", Cliente, 2, "192.0.2.11", "http")]
    [InlineData("127.0.0.1", Cliente, 1, "127.0.0.1", "http")]
    public async Task RespetaLaCadenaDeConfianza(string origen, string cadena, int saltos,
        string esperado, string esquema)
    {
        await using var fabrica = new ApiPruebasFactory();
        await using var app = Configurar(fabrica, Entrada, saltos);
        var respuesta = await Enviar(app, origen, cadena);
        Assert.Equal(esperado, respuesta.Connection.RemoteIpAddress?.ToString());
        Assert.Equal(esquema, respuesta.Request.Scheme);
        Assert.Equal("thresh.test", respuesta.Request.Host.Host);
    }

    [Fact]
    public async Task SinConfiguracion_IgnoraEncabezados()
    {
        await using var fabrica = new ApiPruebasFactory();
        var respuesta = await Enviar(fabrica, Entrada, Cliente);
        Assert.Equal(Entrada, respuesta.Connection.RemoteIpAddress?.ToString());
        Assert.Equal("http", respuesta.Request.Scheme);
    }

    [Fact]
    public async Task Login_SeparaClientesYNoPermiteCambiarElContadorConUnPrefijoFalso()
    {
        await using var fabrica = new ApiPruebasFactory();
        await using var app = Configurar(fabrica, Entrada, 2);
        for (var i = 1; i <= 6; i++)
        {
            var respuesta = await Enviar(app, Entrada, $"192.0.2.{i}, {Cliente}, 198.51.100.4");
            Assert.Equal(i <= 5 ? 400 : 429, respuesta.Response.StatusCode);
        }
        var otro = await Enviar(app, Entrada, "203.0.113.13, 198.51.100.4");
        Assert.Equal(400, otro.Response.StatusCode);
    }

    [Theory]
    [InlineData("0.0.0.0/0", 1)]
    [InlineData("::/0", 1)]
    [InlineData("invalido", 1)]
    [InlineData(Entrada, 0)]
    public async Task ConfiguracionInsegura_NoArranca(string entrada, int saltos)
    {
        await using var fabrica = new ApiPruebasFactory();
        await using var app = Configurar(fabrica, entrada, saltos);
        var error = Assert.Throws<InvalidOperationException>(() => { _ = app.Services; });
        Assert.Contains("ProxyRender", error.Message);
    }

    private static WebApplicationFactory<Program> Configurar(ApiPruebasFactory fabrica, string entrada, int saltos) =>
        fabrica.WithWebHostBuilder(builder => builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ProxyRender:ProxiesConfiables:0"] = entrada,
                ["ProxyRender:ProxiesConfiables:1"] = "198.51.100.0/28",
                ["ProxyRender:LimiteSaltos"] = saltos.ToString()
            })));

    private static Task<HttpContext> Enviar(WebApplicationFactory<Program> app, string origen, string cadena) =>
        app.Server.SendAsync(context =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse(origen);
            context.Request.Scheme = "http";
            context.Request.Host = new HostString("thresh.test");
            context.Request.Path = "/api/auth/login";
            context.Request.Method = "POST";
            context.Request.ContentType = "application/json";
            context.Request.Headers["X-Forwarded-For"] = cadena;
            context.Request.Headers["X-Forwarded-Proto"] = "https";
            context.Request.Headers["X-Forwarded-Host"] = "falso.test";
        });
}
