using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NutriApi.Configuracion;
using NutriApi.Services.RecuperacionPassword;
using NutriApp.Data;
using Xunit;

namespace NutriApi.Tests.Infraestructura;

public sealed class PersistenciaClavesTests : IDisposable
{
    private readonly DirectoryInfo temporal = Directory.CreateTempSubdirectory();
    public void Dispose() => temporal.Delete(true);

    [Fact]
    public void SinConfiguracionConservaValoresPredeterminadosYRechazaConfiguracionParcial()
    {
        var config = new ConfigurationManager();
        var servicios = new ServiceCollection();
        Assert.False(PersistenciaClaves.Configurar(servicios, config));
        config["DataProtection:DirectorioClaves"] = temporal.FullName;
        Assert.Throws<InvalidOperationException>(() => PersistenciaClaves.Configurar(servicios, config));
        config["DataProtection:CertificadoPem"] = "relativo.pem";
        Assert.Throws<InvalidOperationException>(() => PersistenciaClaves.Configurar(servicios, config));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EnlacesSobrevivenReinicioYRespetanRevocacion(bool rotar)
    {
        var usuario = new UsuarioAplicacion { Id = 42, SecurityStamp = Guid.NewGuid().ToString() };
        var pem = CrearPem();
        var casos = new[]
        {
            (TokenOptions.DefaultProvider, UserManager<UsuarioAplicacion>.ConfirmEmailTokenPurpose),
            (TokenOptions.DefaultProvider, "THRESH.ActivacionCuenta.v1"),
            (RecuperacionPasswordTokenProvider.NombreProveedor, "THRESH.RecuperacionAutomatica.v1"),
            (RecuperacionPasswordTokenProvider.NombreProveedor, "THRESH.RecuperacionManual.v1")
        };
        var tokens = new List<string>();
        using (var primero = CrearServicios(pem))
        {
            PersistenciaClaves.Verificar(primero);
            var gestor = primero.GetRequiredService<UserManager<UsuarioAplicacion>>();
            foreach (var (proveedor, proposito) in casos)
                tokens.Add(await gestor.GenerateUserTokenAsync(usuario, proveedor, proposito));
        }
        var xml = File.ReadAllText(Assert.Single(Directory.GetFiles(Directorio, "key-*.xml")));
        Assert.Contains("encryptedSecret", xml);
        Assert.DoesNotContain("<masterKey", xml);

        using var segundo = rotar ? CrearServicios(CrearPem(), pem) : CrearServicios(pem);
        PersistenciaClaves.Verificar(segundo);
        var manager = segundo.GetRequiredService<UserManager<UsuarioAplicacion>>();
        foreach (var esperado in new[] { true, false })
        {
            foreach (var ((proveedor, proposito), token) in casos.Zip(tokens))
                Assert.Equal(esperado, await manager.VerifyUserTokenAsync(usuario, proveedor, proposito, token));
            usuario.SecurityStamp = Guid.NewGuid().ToString();
        }
    }

    [Fact]
    public void RechazaPemInvalidoSinExponerContenidoNiRuta()
    {
        var archivo = Path.Combine(temporal.FullName, "privado.pem");
        File.WriteAllText(archivo, "contenido-invalido");
        var error = Assert.Throws<InvalidOperationException>(() => CrearServicios(archivo));
        Assert.DoesNotContain(archivo, error.ToString());
        Assert.DoesNotContain("contenido-invalido", error.ToString());
    }

    [Fact]
    public void RechazaCertificadoDistintoSinElAnterior()
    {
        using (var primero = CrearServicios(CrearPem()))
            PersistenciaClaves.Verificar(primero);
        using var segundo = CrearServicios(CrearPem());
        Assert.Throws<InvalidOperationException>(() => PersistenciaClaves.Verificar(segundo));
    }

    private string Directorio => Path.Combine(temporal.FullName, "claves");

    private ServiceProvider CrearServicios(string pem, string? anterior = null)
    {
        var config = new ConfigurationManager
        {
            ["DataProtection:DirectorioClaves"] = Directorio,
            ["DataProtection:CertificadoPem"] = pem,
            ["DataProtection:CertificadoAnteriorPem"] = anterior
        };
        var servicios = new ServiceCollection();
        servicios.AddLogging();
        servicios.AddDbContext<NutriAppDbContext>(o => o.UseInMemoryDatabase("Claves"));
        servicios.AddIdentityCore<UsuarioAplicacion>()
            .AddEntityFrameworkStores<NutriAppDbContext>()
            .AddDefaultTokenProviders()
            .AddTokenProvider<RecuperacionPasswordTokenProvider>(RecuperacionPasswordTokenProvider.NombreProveedor);
        Assert.True(PersistenciaClaves.Configurar(servicios, config));
        return servicios.BuildServiceProvider();
    }

    private string CrearPem()
    {
        using var rsa = RSA.Create(2048);
        var solicitud = new CertificateRequest("CN=Prueba", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificado = solicitud.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(1));
        var ruta = Path.Combine(temporal.FullName, Guid.NewGuid() + ".pem");
        File.WriteAllText(ruta, certificado.ExportCertificatePem() + Environment.NewLine + rsa.ExportPkcs8PrivateKeyPem());
        return ruta;
    }
}
