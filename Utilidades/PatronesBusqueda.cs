namespace NutriApi.Utilidades;

public static class PatronesBusqueda
{
    public static string Escapar(string valor)
    {
        return valor.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_");
    }
}
