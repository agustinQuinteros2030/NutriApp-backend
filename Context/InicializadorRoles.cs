using Microsoft.AspNetCore.Identity;

using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace NutriApi.Inicializadores;

public static class InicializadorRoles
{
    public static async Task InicializarAsync(IServiceProvider services)
    {
        string[] roles =
        [
            Roles.Nutricionista,
            Roles.Paciente
        ];

        foreach (var rol in roles)
        {
            // Una inserción fallida puede quedar pendiente en el DbContext.
            // Cada rol usa su propio scope para evitar reintentar la inserción anterior.
            using var scope = services.CreateScope();
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<int>>>();
            if (await roleManager.RoleExistsAsync(rol))
                continue;

            IdentityResult resultado;
            try
            {
                resultado = await roleManager.CreateAsync(new IdentityRole<int>(rol));
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException
                { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "RoleNameIndex" })
            {
                if (!await ExisteEnOtroScopeAsync(services, rol))
                    throw;
                continue;
            }

            if (resultado.Succeeded)
                continue;

            var errores = resultado.Errors.ToArray();
            if (errores.Length > 0
                && errores.All(e => e.Code == nameof(IdentityErrorDescriber.DuplicateRoleName))
                && await ExisteEnOtroScopeAsync(services, rol))
                continue;

            throw new InvalidOperationException(
                $"Error creando el rol {rol}: {string.Join(", ", errores.Select(e => e.Description))}"
            );
        }
    }

    private static async Task<bool> ExisteEnOtroScopeAsync(IServiceProvider services, string rol)
    {
        using var scope = services.CreateScope();
        var manager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<int>>>();
        return await manager.RoleExistsAsync(rol);
    }
}
