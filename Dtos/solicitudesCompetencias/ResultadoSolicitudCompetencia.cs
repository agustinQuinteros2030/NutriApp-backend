namespace NutriApi.DTOs.SolicitudesCompetencias;

public class ResultadoSolicitudCompetencia<T>
{
    public bool Exitoso { get; set; }

    public T? Datos { get; set; }

    public string? Error { get; set; }

    public TipoErrorSolicitudCompetencia TipoError { get; set; } =
        TipoErrorSolicitudCompetencia.Ninguno;
}
