using System.Net;

namespace NutriApi.Services.Email;

public static class PlantillasEmail
{
    // ==========================================
    // ACTIVACIÓN DE CUENTA
    // ==========================================

    public static string ActivacionCuenta(
        string enlaceActivacion
    )
    {
        return CrearPlantilla(
            titulo: "¡Bienvenido a THRESH!",
            subtitulo: "ACTIVACIÓN DE CUENTA",
            mensaje:
                "Tu nutricionista creó una cuenta para vos. "
                + "Activá tu cuenta y establecé tu contraseña "
                + "para acceder a tu espacio personal.",
            textoBoton: "Activar mi cuenta",
            enlace: enlaceActivacion,
            aviso:
                "Este enlace es válido durante 24 horas. "
                + "Si no esperabas este correo, podés ignorarlo "
                + "o consultar con tu nutricionista."
        );
    }

    // ==========================================
    // RECUPERACIÓN DE CONTRASEÑA
    // ==========================================

    public static string RecordatorioCuota(
    DateOnly fechaVencimiento,
    string enlace
)
    {
        return CrearPlantilla(
            titulo: "Tu cuota vence en 3 días",
            subtitulo: "RECORDATORIO DE VENCIMIENTO",
            mensaje:
                "Te recordamos que tu cuota tiene un saldo "
                + "pendiente y vence el "
                + fechaVencimiento.ToString("dd/MM/yyyy")
                + ". Podés consultar los detalles "
                + "ingresando a tu cuenta.",
            textoBoton: "Ingresar a THRESH",
            enlace: enlace,
            aviso:
                "Si ya realizaste el pago recientemente, "
                + "podés consultar con tu nutricionista."
        );
    }
    // ==========================================
    // CONFIRMACIÓN DE EMAIL
    // ==========================================

    public static string ConfirmacionEmail(
        string enlaceConfirmacion
    )
    {
        return CrearPlantilla(
            titulo: "Verificá tu correo electrónico",

            subtitulo: "SEGURIDAD DE TU CUENTA",

            mensaje:
                "Confirmá tu correo electrónico para "
                + "proteger tu cuenta y utilizar las "
                + "funcionalidades asociadas a tu dirección "
                + "de correo en THRESH.",

            textoBoton: "Verificar mi correo",

            enlace: enlaceConfirmacion,

            aviso:
                "Este enlace es válido durante 24 horas. "
                + "Para confirmar tu correo debés iniciar "
                + "sesión en tu propia cuenta. "
                + "Si no solicitaste esta verificación, "
                + "podés ignorar este mensaje."
        );
    }
    public static string RecuperacionPassword(
        string enlaceRecuperacion
    )
    {
        return CrearPlantilla(
            titulo: "Recuperá tu contraseña",
            subtitulo: "SEGURIDAD DE TU CUENTA",
            mensaje:
                "Recibimos una solicitud para restablecer "
                + "la contraseña de tu cuenta en THRESH. "
                + "Presioná el siguiente botón para establecer "
                + "una nueva contraseña.",
            textoBoton: "Restablecer mi contraseña",
            enlace: enlaceRecuperacion,
            aviso:
                "Este enlace es válido durante una hora. "
                + "Si no solicitaste un cambio de contraseña, "
                + "podés ignorar este correo. Tu contraseña "
                + "actual permanecerá sin modificaciones."
        );
    }

    // ==========================================
    // PLANTILLA BASE
    // ==========================================

    private static string CrearPlantilla(
        string titulo,
        string subtitulo,
        string mensaje,
        string textoBoton,
        string enlace,
        string aviso
    )
    {
        var tituloSeguro =
            WebUtility.HtmlEncode(titulo);

        var subtituloSeguro =
            WebUtility.HtmlEncode(subtitulo);

        var mensajeSeguro =
            WebUtility.HtmlEncode(mensaje);

        var botonSeguro =
            WebUtility.HtmlEncode(textoBoton);

        var enlaceSeguro =
            WebUtility.HtmlEncode(enlace);

        var avisoSeguro =
            WebUtility.HtmlEncode(aviso);

        return $"""
            <!DOCTYPE html>
            <html lang="es">
            <head>
                <meta charset="UTF-8">
                <meta name="viewport"
                      content="width=device-width, initial-scale=1.0">
                <title>{tituloSeguro}</title>
            </head>

            <body style="margin:0;padding:24px;
                         background:#f4f4f5;
                         font-family:Arial,sans-serif;
                         color:#18181b;">

                <table role="presentation"
                       width="100%"
                       cellspacing="0"
                       cellpadding="0">

                    <tr>
                        <td align="center">

                            <table role="presentation"
                                   width="100%"
                                   cellspacing="0"
                                   cellpadding="0"
                                   style="max-width:560px;
                                          background:#ffffff;
                                          border-radius:16px;
                                          overflow:hidden;">

                                <tr>
                                    <td style="background:#17181c;
                                               padding:32px;
                                               text-align:center;">

                                        <div style="font-size:32px;
                                                    font-weight:bold;
                                                    color:#ffffff;">
                                            thresh<span style="color:#ef404d;">.</span>
                                        </div>

                                        <p style="color:#b4b4bd;
                                                  font-size:14px;">
                                            Nutrición y bienestar
                                        </p>
                                    </td>
                                </tr>

                                <tr>
                                    <td style="padding:32px;">

                                        <p style="color:#ef404d;
                                                  font-size:12px;
                                                  font-weight:bold;
                                                  letter-spacing:2px;">
                                            {subtituloSeguro}
                                        </p>

                                        <h1 style="font-size:28px;
                                                   margin-bottom:20px;">
                                            {tituloSeguro}
                                        </h1>

                                        <p style="font-size:16px;
                                                  line-height:1.7;">
                                            {mensajeSeguro}
                                        </p>

                                        <table role="presentation"
                                               width="100%"
                                               cellspacing="0"
                                               cellpadding="0">

                                            <tr>
                                                <td align="center"
                                                    style="padding:24px 0;">

                                                    <a href="{enlaceSeguro}"
                                                       style="display:block;
                                                              background:#ef404d;
                                                              color:#ffffff;
                                                              padding:16px 24px;
                                                              border-radius:8px;
                                                              text-decoration:none;
                                                              font-weight:bold;">
                                                        {botonSeguro}
                                                    </a>

                                                </td>
                                            </tr>

                                        </table>

                                        <p style="background:#f4f4f5;
                                                  padding:16px;
                                                  border-radius:8px;
                                                  font-size:13px;
                                                  line-height:1.6;
                                                  color:#52525b;">
                                            {avisoSeguro}
                                        </p>

                                        <hr style="border:0;
                                                   border-top:1px solid #e4e4e7;
                                                   margin:28px 0;">

                                        <p style="text-align:center;
                                                  color:#71717a;
                                                  font-size:12px;">
                                            THRESH · Nutrición y bienestar
                                        </p>

                                        <p style="text-align:center;
                                                  color:#71717a;
                                                  font-size:12px;">
                                            Este correo fue generado automáticamente.
                                        </p>

                                    </td>
                                </tr>

                            </table>

                        </td>
                    </tr>

                </table>

            </body>
            </html>
            """;
    }
}