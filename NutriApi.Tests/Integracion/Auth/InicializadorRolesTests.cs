using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using NutriApi.Inicializadores;
using NutriApp.Data;

namespace NutriApi.Tests.Integracion.Auth;

public sealed class InicializadorRolesTests
{
    [Theory]
    [InlineData(Roles.Nutricionista, "Identity")]
    [InlineData(Roles.Nutricionista, "RoleNameIndex")]
    [InlineData(Roles.Paciente, "Identity")]
    [InlineData(Roles.Paciente, "RoleNameIndex")]
    public async Task DosArranques_ConservanUnaSolaCopiaDeCadaRol(string rol, string conflicto)
    {
        var carrera = new Carrera(rol, conflicto);
        await using var servicios = CrearServicios(carrera);
        var primero = InicializadorRoles.InicializarAsync(servicios);
        await carrera.EnInsercion.Task.WaitAsync(TimeSpan.FromSeconds(10));
        try
        {
            await InicializadorRoles.InicializarAsync(servicios);
        }
        finally
        {
            carrera.Continuar.SetResult();
        }
        await primero;
        await InicializadorRoles.InicializarAsync(servicios);

        using var scope = servicios.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NutriAppDbContext>();
        var nombres = await db.Roles.OrderBy(r => r.Name).Select(r => r.Name).ToArrayAsync();
        Assert.Equal(new[] { Roles.Nutricionista, Roles.Paciente }, nombres);
    }

    [Theory]
    [InlineData("Identity")]
    [InlineData("RoleNameIndex")]
    public async Task DuplicadoSinRolPersistido_PropagaElError(string conflicto)
    {
        var carrera = new Carrera(Roles.Nutricionista, conflicto);
        carrera.Continuar.SetResult();
        await using var servicios = CrearServicios(carrera);
        var error = await Record.ExceptionAsync(() => InicializadorRoles.InicializarAsync(servicios));
        if (conflicto == "Identity")
            Assert.IsType<InvalidOperationException>(error);
        else
            Assert.IsType<DbUpdateException>(error);
    }

    [Theory]
    [InlineData("PK_AspNetRoles")]
    [InlineData("Mixto")]
    public async Task OtrosErrores_NoSeOcultanAunqueElRolYaExista(string conflicto)
    {
        var carrera = new Carrera(Roles.Nutricionista, conflicto);
        await using var servicios = CrearServicios(carrera);
        var primero = InicializadorRoles.InicializarAsync(servicios);
        await carrera.EnInsercion.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await InicializadorRoles.InicializarAsync(servicios);
        carrera.Continuar.SetResult();
        if (conflicto == "Mixto")
            await Assert.ThrowsAsync<InvalidOperationException>(() => primero);
        else
            await Assert.ThrowsAsync<DbUpdateException>(() => primero);
    }

    private static ServiceProvider CrearServicios(Carrera carrera)
    {
        var servicios = new ServiceCollection();
        var nombre = Guid.NewGuid().ToString();
        servicios.AddLogging();
        servicios.AddSingleton(carrera);
        servicios.AddDbContext<NutriAppDbContext>(o => o.UseInMemoryDatabase(nombre));
        servicios.AddIdentityCore<UsuarioAplicacion>()
            .AddRoles<IdentityRole<int>>()
            .AddEntityFrameworkStores<NutriAppDbContext>()
            .AddRoleStore<AlmacenConcurrente>();
        return servicios.BuildServiceProvider(validateScopes: true);
    }

    private sealed class Carrera(string rol, string conflicto)
    {
        public string Rol => rol;
        public string Conflicto => conflicto;
        public TaskCompletionSource EnInsercion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Continuar { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    // InMemory no implementa el índice único de PostgreSQL. Intercalamos dos arranques
    // reales y simulamos únicamente el resultado de la inserción que pierde la carrera.
    private sealed class AlmacenConcurrente(NutriAppDbContext db, Carrera carrera)
        : RoleStore<IdentityRole<int>, NutriAppDbContext, int>(db)
    {
        public override async Task<IdentityResult> CreateAsync(IdentityRole<int> role, CancellationToken token = default)
        {
            if (role.Name != carrera.Rol || !carrera.EnInsercion.TrySetResult())
                return await base.CreateAsync(role, token);

            await carrera.Continuar.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
            var duplicado = new IdentityErrorDescriber().DuplicateRoleName(carrera.Rol);
            if (carrera.Conflicto == "Identity")
                return IdentityResult.Failed(duplicado);
            if (carrera.Conflicto == "Mixto")
                return IdentityResult.Failed(duplicado, new IdentityErrorDescriber().DefaultError());

            Context.Roles.Add(role);
            throw new DbUpdateException("Conflicto simulado", new PostgresException(
                "Duplicado", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation,
                constraintName: carrera.Conflicto));
        }
    }
}
