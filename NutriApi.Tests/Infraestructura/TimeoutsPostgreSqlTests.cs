using Npgsql;
using NutriApi.Configuracion;

namespace NutriApi.Tests.Infraestructura;

public sealed class TimeoutsPostgreSqlTests
{
    [Theory]
    [InlineData("", 15, 30, 2000)]
    [InlineData("Timeout=0;Command Timeout=0;Cancellation Timeout=0", 15, 30, 2000)]
    [InlineData("Timeout=8;CommandTimeout=60;Cancellation Timeout=750", 8, 60, 750)]
    [InlineData("Timeout=1;Cancellation Timeout=-1", 1, 30, -1)]
    [InlineData("Command Timeout=45;Cancellation Timeout=0", 15, 45, 2000)]
    public void AplicaLimitesSinAbrirConexionNiAlterarElPool(
        string opciones, int espera, int comando, int cancelacion)
    {
        var builder = new NpgsqlConnectionStringBuilder(opciones)
        {
            Host = "127.0.0.1",
            Port = 1,
            Pooling = true,
            MinPoolSize = 0,
            MaxPoolSize = 5,
            ConnectionIdleLifetime = 30
        };

        TimeoutsPostgreSql.Aplicar(builder);

        var efectiva = new NpgsqlConnectionStringBuilder(builder.ConnectionString);
        Assert.True(efectiva.ShouldSerialize("Timeout"));
        Assert.True(efectiva.ShouldSerialize("Command Timeout"));
        Assert.True(efectiva.ShouldSerialize("Cancellation Timeout"));
        Assert.Equal(cancelacion, efectiva.CancellationTimeout);
        Assert.True(efectiva.Pooling);
        Assert.Equal(0, efectiva.MinPoolSize);
        Assert.Equal(5, efectiva.MaxPoolSize);
        Assert.Equal(30, efectiva.ConnectionIdleLifetime);

        using var conexion = new NpgsqlConnection(builder.ConnectionString);
        using var consulta = conexion.CreateCommand();
        Assert.Equal(espera, conexion.ConnectionTimeout);
        Assert.Equal(comando, consulta.CommandTimeout);
        Assert.Equal(System.Data.ConnectionState.Closed, conexion.State);
    }
}
