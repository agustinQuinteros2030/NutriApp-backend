namespace NutriApi.Services.Email;

public interface IEmailService
{
    Task<ResultadoEnvioEmail> EnviarAsync(
        string destinatario,
        string asunto,
        string contenidoHtml,
        CancellationToken cancellationToken = default
    );
}