using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;

namespace NutriApi.Configuracion;

internal static class PersistenciaClaves
{
    internal static bool Configurar(IServiceCollection servicios, IConfiguration configuracion)
    {
        var ruta = configuracion["DataProtection:DirectorioClaves"];
        var pem = configuracion["DataProtection:CertificadoPem"];
        var anterior = configuracion["DataProtection:CertificadoAnteriorPem"];
        if (ruta is null && pem is null && anterior is null)
            return false;

        if (!Path.IsPathFullyQualified(ruta ?? "") || !Path.IsPathFullyQualified(pem ?? "") ||
            (anterior != null && !Path.IsPathFullyQualified(anterior)))
            throw new InvalidOperationException("Data Protection requiere rutas absolutas para el directorio y el certificado.");

        try
        {
            var certificado = LeerCertificado(pem!);
            var proteccion = servicios.AddDataProtection()
                .SetApplicationName("THRESH.Identity.v1")
                .PersistKeysToFileSystem(Directory.CreateDirectory(ruta!))
                .ProtectKeysWithCertificate(certificado);

            if (anterior != null)
                proteccion.UnprotectKeysWithAnyCertificate(certificado, LeerCertificado(anterior));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException)
        {
            throw new InvalidOperationException("Revisá el directorio de Data Protection y los certificados PEM con clave privada RSA.");
        }
    }

    private static X509Certificate2 LeerCertificado(string ruta)
    {
        var certificado = X509Certificate2.CreateFromPemFile(ruta);
        using var clave = certificado.GetRSAPrivateKey();
        if (clave is null)
            throw new CryptographicException();
        return certificado;
    }

    internal static void Verificar(IServiceProvider servicios)
    {
        try
        {
            // Las claves vencidas aún pueden respaldar enlaces emitidos en las últimas 24 h.
            var limite = DateTimeOffset.UtcNow.AddHours(-24);
            foreach (var clave in servicios.GetRequiredService<IKeyManager>().GetAllKeys())
                if (!clave.IsRevoked && clave.ExpirationDate >= limite && clave.CreateEncryptor() is null)
                    throw new CryptographicException();

            var protector = servicios.GetRequiredService<IDataProtectionProvider>()
                .CreateProtector("THRESH.VerificacionArranque");
            if (protector.Unprotect(protector.Protect("ok")) != "ok")
                throw new CryptographicException();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or InvalidOperationException)
        {
            throw new InvalidOperationException("No se pudieron verificar las claves persistentes de Data Protection.");
        }
    }
}
