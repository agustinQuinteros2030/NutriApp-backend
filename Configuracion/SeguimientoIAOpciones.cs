namespace NutriApi.Configuracion;

public sealed class SeguimientoIAOpciones
{
    public const string Seccion = "SeguimientoIA";

    public bool Habilitada { get; set; } = true;
    public string Modelo { get; set; } = "openai/gpt-oss-120b";
    public int TimeoutSegundos { get; set; } = 30;
    public int MaxTokensSalida { get; set; } = 1800;
    public int MaxBytesEntrada { get; set; } = 16000;
    public int MaxBytesSalida { get; set; } = 10000;
    public int VentanaDuplicadosSegundos { get; set; } = 120;
    public ControlConsumoIAOpciones Consumo { get; set; } = new();

    public bool EsValida() => (!Habilitada || !string.IsNullOrWhiteSpace(Modelo)) && Modelo is { Length: <= 160 }
        && TimeoutSegundos is >= 1 and <= 120
        && MaxTokensSalida is >= 100 and <= 6000
        && MaxBytesEntrada is >= 1024 and <= 32000
        && MaxBytesSalida is >= 512 and <= 32000
        && VentanaDuplicadosSegundos is >= 10 and <= 3600
        && Consumo.EsValida();
}
