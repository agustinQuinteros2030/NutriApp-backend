namespace NutriApi.Configuracion;

public class EmailOpciones
{
    public const string Seccion = "Email";

    public bool Habilitado { get; set; } = false;

    public string ApiKey { get; set; } = string.Empty;

    public string FromEmail { get; set; } = string.Empty;

    public string FromName { get; set; } = "THRESH";

    public string FrontendUrl { get; set; } = string.Empty;

    public int LimiteDiarioIntentos { get; set; } = 120;
}