using System.ComponentModel.DataAnnotations;

namespace NutriApi.DTOs.ConfirmacionEmail;

public class ConfirmarEmailDto
{
    [Required(
        ErrorMessage = "El token es obligatorio."
    )]
    [StringLength(
        4096,
        ErrorMessage = "El token no es válido."
    )]
    public string Token { get; set; } = string.Empty;
}