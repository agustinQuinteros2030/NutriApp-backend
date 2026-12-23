using Npgsql;

namespace NutriApi.Configuracion;

internal static class TimeoutsPostgreSql
{
    // Límites por intento. La cadena de conexión de cada entorno puede definir
    // tiempos finitos distintos. En Npgsql, cero significa espera ilimitada.
    public static void Aplicar(NpgsqlConnectionStringBuilder conexion)
    {
        if (!conexion.ShouldSerialize("Timeout") || conexion.Timeout == 0)
            conexion.Timeout = 15;

        if (!conexion.ShouldSerialize("Command Timeout") || conexion.CommandTimeout == 0)
            conexion.CommandTimeout = 30;

        // Este valor se expresa en milisegundos. -1 omite la espera de confirmación.
        if (!conexion.ShouldSerialize("Cancellation Timeout") || conexion.CancellationTimeout == 0)
            conexion.CancellationTimeout = 2000;
    }
}
