namespace NutriApi.Configuracion;

public sealed class InteligenciaArtificialOpciones
{
    public const string Seccion = "InteligenciaArtificial";

    public bool Habilitada { get; set; } = false;

    public string Proveedor { get; set; } = "Groq";

    public string ApiKey { get; set; } = string.Empty;

    public string Modelo { get; set; } = "openai/gpt-oss-120b";

    public int TimeoutSegundos { get; set; } = 45;

    public int MaxTokensSalida { get; set; } = 3000;
}