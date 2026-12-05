namespace NutriApi.Configuracion;

public class RecordatoriosCuotasOpciones
{
    public const string Seccion =
        "RecordatoriosCuotas";

    public bool Habilitado { get; set; } = false;

    public string[] CorreosPrueba { get; set; } =
        Array.Empty<string>();
}