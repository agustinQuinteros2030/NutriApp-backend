using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NutriApi.Configuracion;
using NutriApp.Data;

namespace NutriApi.Tests.Infraestructura;

public sealed class PoolPostgreSqlTests
{
    private const string BaseLocal = "Host=127.0.0.1;Port=1;Database=prueba_pool;Username=prueba;";

    [Theory]
    [InlineData("", 5)]
    [InlineData("Maximum Pool Size=5", 5)]
    [InlineData("MaxPoolSize=2", 2)]
    [InlineData("Maximum Pool Size=1", 1)]
    [InlineData("Maximum Pool Size=0", 5)]
    [InlineData("Maximum Pool Size=100;Minimum Pool Size=10", 5)]
    [InlineData("Pooling=false;Connection Idle Lifetime=300", 5)]
    public void LimitaLaCapacidadPorInstancia(string ajustes, int maximo)
    {
        var cadena = PoolPostgreSql.PrepararConexion(BaseLocal + ajustes);
        var conexion = new NpgsqlConnectionStringBuilder(cadena);
        Assert.True(conexion.Pooling);
        Assert.Equal(maximo, conexion.MaxPoolSize);
        Assert.Equal(0, conexion.MinPoolSize);
        Assert.Equal(30, conexion.ConnectionIdleLifetime);
        Assert.Equal(cadena, PoolPostgreSql.PrepararConexion(cadena));
    }

    [Fact]
    public void ConservaLosTimeoutsYLasOpcionesDeTransporte()
    {
        var conexion = new NpgsqlConnectionStringBuilder(PoolPostgreSql.PrepararConexion(
            BaseLocal + "Timeout=8;Command Timeout=45;Cancellation Timeout=900;SSL Mode=Require"));
        Assert.Equal(8, conexion.Timeout);
        Assert.Equal(45, conexion.CommandTimeout);
        Assert.Equal(900, conexion.CancellationTimeout);
        Assert.Equal(SslMode.Require, conexion.SslMode);
    }

    [Fact]
    public void EfUsaElPoolLimitadoSinAbrirConexionesAlCrearContextos()
    {
        var cadena = PoolPostgreSql.PrepararConexion(BaseLocal + "MaxPoolSize=3");
        var origen = new NpgsqlDataSourceBuilder(cadena);
        PoolPostgreSql.Identificar(origen);
        Assert.Equal("THRESH.PostgreSQL", origen.Name);

        var opciones = new DbContextOptionsBuilder<NutriAppDbContext>()
            .UseNpgsql(cadena, pg => pg.ConfigureDataSource(PoolPostgreSql.Identificar))
            .Options;
        using var primero = new NutriAppDbContext(opciones);
        using var segundo = new NutriAppDbContext(opciones);
        var a = primero.Database.GetDbConnection();
        var b = segundo.Database.GetDbConnection();
        Assert.NotSame(a, b);
        Assert.Equal(a.ConnectionString, b.ConnectionString);
        Assert.Equal(3, new NpgsqlConnectionStringBuilder(a.ConnectionString).MaxPoolSize);
        Assert.Equal(ConnectionState.Closed, a.State);
        Assert.Equal(ConnectionState.Closed, b.State);
    }
}
