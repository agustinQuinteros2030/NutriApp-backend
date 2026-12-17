using NutriApi.Calculos;
using NutriApi.DTOs.Dietas;

namespace NutriApi.Services.Dietas;

public interface IDietaService
{
    Task<ResultadoDieta<DietaDetalleDto>> CrearAsync(
        int nutricionistaId,
        int pacienteId,
        CrearDietaDto dto
    );

    Task<ResultadoDieta<List<DietaListadoDto>>> ObtenerTodasAsync(
        int nutricionistaId,
        int pacienteId
    );

    Task<ResultadoDieta<DietaDetalleDto>> ObtenerPorIdAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId
    );

    Task<ResultadoDieta<DietaEditorDto>> ObtenerEditorAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        CancellationToken cancellationToken = default
    );

    Task<ResultadoEdicionDieta<DietaEditorDto>> GuardarEditorAsync(
        int nutricionistaId,
        int pacienteId,
        int? dietaId,
        GuardarDietaEditorDto dto,
        string? revision,
        CancellationToken cancellationToken = default
    );

    Task<ResultadoEdicionDieta<PrevisualizacionDietaEditorDto>> PrevisualizarEditorAsync(
        int nutricionistaId,
        int pacienteId,
        int? dietaId,
        GuardarDietaEditorDto dto,
        CancellationToken cancellationToken = default
    );

    Task<ResultadoDieta<DietaDetalleDto>> EditarAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        EditarDietaDto dto
    );

    Task<ResultadoDieta<DietaDetalleDto>> ActivarAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId
    );

    Task<ResultadoDieta<DietaDetalleDto>> ArchivarAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId
    );

    Task<ResultadoDieta<bool>> EliminarAsync(int nutricionistaId, int pacienteId, int dietaId);

    Task<ResultadoDieta<DietaDetalleDto>> DuplicarAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId
    );

    Task<ResultadoDieta<DietaDetalleDto>> CopiarAOtroPacienteAsync(
        int nutricionistaId,
        int pacienteOrigenId,
        int dietaId,
        int pacienteDestinoId
    );

    Task<ResultadoDieta<DietaDetalleDto>> ProgramarActivacionAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        ProgramarActivacionDietaDto dto
    );

    Task<ResultadoDieta<DietaDetalleDto>> CancelarActivacionProgramadaAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId
    );

    Task<int> ProcesarActivacionesProgramadasAsync(
     CancellationToken cancellationToken = default
 );

    Task<ResultadoDieta<DietaDetalleDto>> ActualizarObjetivosNutricionalesAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        ActualizarObjetivosNutricionalesDto dto
    );

    Task<ResultadoDieta<DistribucionNutricionalDto>> ObtenerDistribucionNutricionalAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId
    );

    Task<ResultadoDieta<BalanceNutricionalDiarioDto>> ObtenerBalanceNutricionalDiarioAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId
    );

    Task<ResultadoDieta<ComparacionAlternativasDietaDto>> ObtenerComparacionCaloricaPorSeccionAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId
    );

    Task<ResultadoDieta<SimulacionAjustesPorcionesDto>> ObtenerSugerenciasAjustePorcionesAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId
    );

    Task<ResultadoDieta<SimulacionAjustesPorcionesV2Dto>> ObtenerSugerenciasAjustePorcionesV2Async(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId,
        PrioridadAjusteNutricional prioridad
    );
}
