namespace NutriApi.DTOs.Pagos;

public class GestionMensualCobrosDto
{
    public DateOnly Periodo { get; set; }
    public DateOnly FechaCorte { get; set; }

    public ResumenGestionMensualDto Resumen { get; set; } = new();

    public List<PacienteGestionMensualDto> Pacientes { get; set; } = new();
}

public class ResumenGestionMensualDto
{
    public int TotalPacientes { get; set; }
    public int PacientesActivosSinCuota { get; set; }

    public int CantidadCuotasEmitidas { get; set; }
    public int CantidadCuotasAnuladas { get; set; }

    public decimal TotalCuotasEmitidas { get; set; }
    public decimal TotalAbonado { get; set; }
    public decimal TotalPendiente { get; set; }
    public decimal TotalVencido { get; set; }
}

public class PacienteGestionMensualDto
{
    public int PacienteId { get; set; }

    public string Nombre { get; set; } = string.Empty;
    public string Apellido { get; set; } = string.Empty;

    public bool Activo { get; set; }

    public string Estado { get; set; } = "SinCuota";

    public CuotaPacienteDto? Cuota { get; set; }

    public bool PuedeGenerarCuota { get; set; }
    public bool PuedeRegistrarCobro { get; set; }
}

public class GenerarCuotasMasivasDto
{
    public DateOnly Periodo { get; set; }

    public string Concepto { get; set; } = "Cuota mensual";

    public decimal Monto { get; set; }

    public DateOnly FechaVencimiento { get; set; }

    public string? Observaciones { get; set; }

    public List<GenerarCuotaPacienteItemDto>? Pacientes { get; set; }
}

public class GenerarCuotaPacienteItemDto
{
    public int PacienteId { get; set; }

    public decimal? Monto { get; set; }

    public DateOnly? FechaVencimiento { get; set; }
}

public class ResultadoGeneracionCuotasDto
{
    public DateOnly Periodo { get; set; }

    public int TotalSolicitadas { get; set; }

    public int Creadas { get; set; }
    public int Omitidas { get; set; }
    public int Rechazadas { get; set; }

    public decimal TotalEmitido { get; set; }

    public List<ResultadoGeneracionCuotaItemDto> Resultados { get; set; } = new();
}

public class ResultadoGeneracionCuotaItemDto
{
    public int PacienteId { get; set; }

    public string Estado { get; set; } = string.Empty;

    public string? Mensaje { get; set; }

    public CuotaPacienteDto? Cuota { get; set; }
}
