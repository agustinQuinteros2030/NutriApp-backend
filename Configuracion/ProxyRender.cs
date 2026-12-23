using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace NutriApi.Configuracion;

internal static class ProxyRender
{
    public static ForwardedHeadersOptions? Leer(IConfiguration configuracion)
    {
        // El filtro automático del host se ejecutaría antes de nuestra lista de confianza.
        if (configuracion.GetValue<bool>("FORWARDEDHEADERS_ENABLED"))
            throw new InvalidOperationException(
                "Desactivá ASPNETCORE_FORWARDEDHEADERS_ENABLED y configurá ProxyRender:ProxiesConfiables.");

        var seccion = configuracion.GetSection("ProxyRender");
        if (!seccion.Exists())
            return null;

        var opciones = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            ForwardLimit = seccion.GetValue("LimiteSaltos", 1)
        };
        if (opciones.ForwardLimit is < 1 or > 8)
            throw new InvalidOperationException("ProxyRender:LimiteSaltos debe estar entre 1 y 8.");

        opciones.KnownProxies.Clear();
        opciones.KnownIPNetworks.Clear();
        foreach (var entrada in seccion.GetSection("ProxiesConfiables").GetChildren())
        {
            var valor = entrada.Value?.Trim();
            if (IPAddress.TryParse(valor, out var ip) && !ip.Equals(IPAddress.Any) && !ip.Equals(IPAddress.IPv6Any))
                opciones.KnownProxies.Add(ip);
            else if (System.Net.IPNetwork.TryParse(valor, out var red) && red.PrefixLength > 0)
                opciones.KnownIPNetworks.Add(red);
            else
                throw new InvalidOperationException("Dirección o red inválida en ProxyRender:ProxiesConfiables.");
        }

        // ASP.NET Core interpreta ambas colecciones vacías como confianza irrestricta.
        if (opciones.KnownProxies.Count == 0 && opciones.KnownIPNetworks.Count == 0)
            throw new InvalidOperationException("Configurá al menos un proxy en ProxyRender:ProxiesConfiables.");

        return opciones;
    }
}
