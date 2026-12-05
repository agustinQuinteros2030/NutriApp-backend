namespace NutriApi.Services.ConfirmacionEmail;

public enum ResultadoConfirmacionEmail
{
    Aceptado = 0,

    Confirmado = 1,

    YaConfirmado = 2,

    NoEncontrado = 3,

    Validacion = 4,

    TokenInvalido = 5,

    LimiteAlcanzado = 6,

    NoConfigurado = 7,

    Rechazado = 8,

    Incierto = 9,

    ErrorInterno = 10
}