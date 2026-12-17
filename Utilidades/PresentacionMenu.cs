namespace NutriApi.Utilidades;

internal static class PresentacionMenu
{
    internal static string Nombre(string? nombre, int orden) =>
        string.IsNullOrWhiteSpace(nombre) ? $"Menú {Math.Max(1, orden)}" : nombre;
}
