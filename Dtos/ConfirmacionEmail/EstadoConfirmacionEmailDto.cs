namespace NutriApi.DTOs.ConfirmacionEmail;

public class EstadoConfirmacionEmailDto
{
    public string Email { get; set; } = string.Empty;

    public bool EmailConfirmado { get; set; }
}