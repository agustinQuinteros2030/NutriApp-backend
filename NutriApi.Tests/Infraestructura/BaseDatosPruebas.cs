using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NutriApp.Data;

namespace NutriApi.Tests.Infraestructura;

public sealed class BaseDatosPruebas : IAsyncDisposable
{
    private readonly DbContextOptions<NutriAppDbContext> _options;

    private BaseDatosPruebas()
    {
        var nombreBaseDatos = $"thresh_test_{Guid.NewGuid():N}";

        var raiz = new InMemoryDatabaseRoot();

        _options = new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseInMemoryDatabase(nombreBaseDatos, raiz)
            .Options;
    }

    public static async Task<BaseDatosPruebas> CrearAsync()
    {
        var baseDatos = new BaseDatosPruebas();

        await using var context = baseDatos.CrearContexto();

        await context.Database.EnsureCreatedAsync();

        return baseDatos;
    }

    public NutriAppDbContext CrearContexto()
    {
        return new NutriAppDbContext(_options);
    }

    public async ValueTask DisposeAsync()
    {
        await using var context = CrearContexto();

        await context.Database.EnsureDeletedAsync();
    }
}