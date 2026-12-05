using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using NutriApp.Models.Usuarios;

namespace NutriApi.Services.RecuperacionPassword;

public sealed class RecuperacionPasswordTokenOptions
    : DataProtectionTokenProviderOptions
{
    public RecuperacionPasswordTokenOptions()
    {
        Name = "THRESH.RecuperacionPassword.v1";

        TokenLifespan = TimeSpan.FromHours(1);
    }
}

public sealed class RecuperacionPasswordTokenProvider
    : DataProtectorTokenProvider<UsuarioAplicacion>
{
    public const string NombreProveedor =
        "RecuperacionPassword";

    public RecuperacionPasswordTokenProvider(
        IDataProtectionProvider dataProtectionProvider,
        IOptions<RecuperacionPasswordTokenOptions> options,
        ILogger<
            DataProtectorTokenProvider<UsuarioAplicacion>
        > logger
    )
        : base(
            dataProtectionProvider,
            options,
            logger
        )
    {
    }
}