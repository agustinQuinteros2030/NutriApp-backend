using Npgsql;

namespace NutriApi.Configuracion;

internal static class PoolPostgreSql
{
    // Techo por instancia. En modo sesión cada conexión física ocupa una sesión del pooler.
    private const int Maximo = 5;

    public static string PrepararConexion(string cadena)
    {
        var conexion = new NpgsqlConnectionStringBuilder(cadena)
        {
            IncludeErrorDetail = false,
            LogParameters = false,
            Pooling = true,
            MinPoolSize = 0,
            ConnectionIdleLifetime = 30
        };

        // Un entorno puede reservar menos capacidad mediante Maximum Pool Size.
        if (!conexion.ShouldSerialize("Maximum Pool Size") || conexion.MaxPoolSize is < 1 or > Maximo)
            conexion.MaxPoolSize = Maximo;

        TimeoutsPostgreSql.Aplicar(conexion);
        return conexion.ConnectionString;
    }

    public static void Identificar(NpgsqlDataSourceBuilder origen) => origen.Name = "THRESH.PostgreSQL";
}
