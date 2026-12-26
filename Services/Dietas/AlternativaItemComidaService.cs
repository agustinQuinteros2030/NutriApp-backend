using Microsoft.EntityFrameworkCore;
using NutriApi.Calculos;
using NutriApi.DTOs.Dietas;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Enums.Alimentos;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Dietas;

namespace NutriApi.Services.Dietas;

public class AlternativaItemComidaService : IAlternativaItemComidaService
{
    private readonly NutriAppDbContext _context;

    public AlternativaItemComidaService(NutriAppDbContext context)
    {
        _context = context;
    }

    // ==========================================
    // AGREGAR ALTERNATIVA
    // ==========================================

    private async Task<ResultadoDieta<AlternativaItemComidaDto>> AgregarInternaAsync(
        SnapshotNutricionalDieta? captura,
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId,
        int seccionId,
        int opcionId,
        int itemId,
        AgregarAlternativaItemComidaDto dto
    )
    {
        await ContenidoDietaActiva.BloquearCatalogoAsync(_context, nutricionistaId);
        var item = await ObtenerItemAsync(
            nutricionistaId,
            pacienteId,
            dietaId,
            comidaId,
            seccionId,
            opcionId,
            itemId
        );

        if (item is null)
        {
            return Error<AlternativaItemComidaDto>(
                "Ítem no encontrado.",
                TipoErrorDieta.NoEncontrado
            );
        }

        // ======================================
        // DIETA ARCHIVADA
        // ======================================

        if (item.EstadoDieta == EstadoDieta.Archivada)
        {
            return Error<AlternativaItemComidaDto>(
                "No se puede modificar una dieta archivada.",
                TipoErrorDieta.Validacion
            );
        }

        // ======================================
        // MISMO ALIMENTO
        // ======================================

        if (item.AlimentoId == dto.AlimentoId)
        {
            return Error<AlternativaItemComidaDto>(
                "El alimento alternativo no puede ser el mismo que el alimento original.",
                TipoErrorDieta.Validacion
            );
        }

        // ======================================
        // ALIMENTO ALTERNATIVO
        // ======================================

        var alimentoAlternativo = await _context
            .Alimentos.AsNoTracking()
            .FirstOrDefaultAsync(a =>
                a.Id == dto.AlimentoId && a.NutricionistaId == nutricionistaId
            );

        if (alimentoAlternativo is null)
        {
            return Error<AlternativaItemComidaDto>(
                "Alimento alternativo no encontrado.",
                TipoErrorDieta.Validacion
            );
        }

        if (!alimentoAlternativo.Activo)
        {
            return Error<AlternativaItemComidaDto>(
                "No se puede utilizar un alimento inactivo.",
                TipoErrorDieta.Validacion
            );
        }

        // ======================================
        // GRUPO DE EQUIVALENCIA
        // ======================================

        var grupo = await _context
            .GruposEquivalencias.AsNoTracking()
            .FirstOrDefaultAsync(g =>
                g.Id == dto.GrupoEquivalenciaId && g.NutricionistaId == nutricionistaId
            );

        if (grupo is null)
        {
            return Error<AlternativaItemComidaDto>(
                "Grupo de equivalencias no encontrado.",
                TipoErrorDieta.Validacion
            );
        }

        if (!grupo.Activo)
        {
            return Error<AlternativaItemComidaDto>(
                "El grupo de equivalencias está inactivo.",
                TipoErrorDieta.Validacion
            );
        }

        if (!Enum.IsDefined(grupo.Criterio))
        {
            return Error<AlternativaItemComidaDto>(
                "El grupo posee un criterio de equivalencia inválido.",
                TipoErrorDieta.Validacion
            );
        }

        // ======================================
        // PERTENENCIA DEL ALIMENTO ORIGINAL
        // ======================================

        /*
         * EquivalenciaAlimento deja de representar
         * una regla matemática manual.
         *
         * Ahora la utilizamos para determinar que:
         *
         * "este alimento pertenece a este grupo".
         *
         * Por ejemplo:
         *
         * Grupo = Carbohidratos
         *
         * Arroz pertenece
         * Papa pertenece
         * Fideos pertenecen
         */

        var equivalenciaOrigen = await _context
            .EquivalenciasAlimentos.AsNoTracking()
            .FirstOrDefaultAsync(e =>
                e.GrupoEquivalenciaId == grupo.Id && e.AlimentoId == item.AlimentoId && e.Activa
            );

        if (equivalenciaOrigen is null)
        {
            return Error<AlternativaItemComidaDto>(
                "El alimento original no pertenece al grupo de equivalencias seleccionado.",
                TipoErrorDieta.Validacion
            );
        }

        // ======================================
        // PERTENENCIA DEL ALIMENTO ALTERNATIVO
        // ======================================

        var equivalenciaAlternativa = await _context
            .EquivalenciasAlimentos.AsNoTracking()
            .FirstOrDefaultAsync(e =>
                e.GrupoEquivalenciaId == grupo.Id
                && e.AlimentoId == alimentoAlternativo.Id
                && e.Activa
            );

        if (equivalenciaAlternativa is null)
        {
            return Error<AlternativaItemComidaDto>(
                "El alimento alternativo no pertenece al grupo de equivalencias seleccionado.",
                TipoErrorDieta.Validacion
            );
        }

        // ======================================
        // VALIDAR UNIDAD DEL ITEM
        // ======================================

        /*
         * Para poder calcular automáticamente
         * los nutrientes necesitamos que la cantidad
         * indicada en la dieta utilice la misma
         * unidad base del alimento.
         *
         * Ejemplo:
         *
         * Arroz:
         * UnidadBase = Gramos
         *
         * 100 Gramos -> OK
         * 2 Porciones -> no podemos inferir gramos.
         */

        if (item.UnidadMedida != item.Alimento.UnidadBase)
        {
            return Error<AlternativaItemComidaDto>(
                $"El alimento '{item.Alimento.Nombre}' debe utilizar la unidad base '{item.Alimento.UnidadBase}' para calcular equivalencias automáticamente.",
                TipoErrorDieta.Validacion
            );
        }

        // ======================================
        // VALIDAR CÁLCULO NUTRICIONAL
        // ======================================

        var existente = await _context.AlternativasItemsComidas.FirstOrDefaultAsync(a =>
            a.ItemOpcionComidaId == itemId && a.AlimentoId == alimentoAlternativo.Id
        );
        if (captura is not null)
        {
            item = item with { Alimento = captura.Resolver(item.Alimento) };
            alimentoAlternativo = captura.Resolver(alimentoAlternativo);
            // El grupo se consultó sin seguimiento. Solo una reactivación conserva su criterio.
            if (existente is not null && captura.Alternativas.TryGetValue(existente.Id, out var copia)
                && copia.GrupoEquivalenciaId == grupo.Id)
            {
                grupo.Criterio = copia.Criterio;
                grupo.Nombre = copia.NombreGrupo;
            }
        }
        var errorCalculo = ValidarCalculoAutomatico(
            item.Alimento, alimentoAlternativo, grupo.Criterio, item.Cantidad);
        if (errorCalculo is not null)
        {
            return Error<AlternativaItemComidaDto>(errorCalculo, TipoErrorDieta.Validacion);
        }

        // ======================================
        // VER DUPLICADO
        // ======================================

        /*
         * Existe un índice único:
         *
         * ItemOpcionComidaId + AlimentoId
         *
         * Si existía pero estaba inactiva,
         * la reactivamos.
         */

        if (existente is not null)
        {
            if (existente.Activa)
            {
                return Error<AlternativaItemComidaDto>(
                    "El alimento ya está agregado como alternativa.",
                    TipoErrorDieta.Validacion
                );
            }

            existente.Activa = true;

            existente.GrupoEquivalenciaId = grupo.Id;

            await _context.SaveChangesAsync();

            return new ResultadoDieta<AlternativaItemComidaDto>
            {
                Exitoso = true,

                Datos = CrearDto(
                    existente.Id,
                    item.Alimento,
                    alimentoAlternativo,
                    grupo.Id,
                    grupo.Nombre,
                    item.Cantidad,
                    grupo.Criterio,
                    true
                ),

                TipoError = TipoErrorDieta.Ninguno,
            };
        }

        // ======================================
        // CREAR ALTERNATIVA
        // ======================================

        var alternativa = new AlternativaItemComida
        {
            ItemOpcionComidaId = itemId,

            AlimentoId = alimentoAlternativo.Id,

            GrupoEquivalenciaId = grupo.Id,

            Activa = true,
        };

        _context.AlternativasItemsComidas.Add(alternativa);

        await _context.SaveChangesAsync();

        return new ResultadoDieta<AlternativaItemComidaDto>
        {
            Exitoso = true,

            Datos = CrearDto(
                alternativa.Id,
                item.Alimento,
                alimentoAlternativo,
                grupo.Id,
                grupo.Nombre,
                item.Cantidad,
                grupo.Criterio,
                true
            ),

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    // ==========================================
    // LISTAR ALTERNATIVAS
    // ==========================================

    public Task<ResultadoDieta<List<AlternativaItemComidaDto>>> ObtenerTodasAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId,
        int seccionId,
        int opcionId,
        int itemId,
        bool incluirInactivas
    ) =>
        ConcurrenciaDietaPaciente.LeerInstantaneaAsync(_context,
            () => ConsultarTodasAsync(nutricionistaId, pacienteId, dietaId, comidaId, seccionId, opcionId, itemId, incluirInactivas));

    private async Task<ResultadoDieta<List<AlternativaItemComidaDto>>> ConsultarTodasAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId,
        int seccionId,
        int opcionId,
        int itemId,
        bool incluirInactivas
    )
    {
        var item = await ObtenerItemAsync(
            nutricionistaId,
            pacienteId,
            dietaId,
            comidaId,
            seccionId,
            opcionId,
            itemId
        );

        if (item is null)
        {
            return Error<List<AlternativaItemComidaDto>>(
                "Ítem no encontrado.",
                TipoErrorDieta.NoEncontrado
            );
        }

        var captura = await new SnapshotNutricionalDietaService(_context, TimeProvider.System)
            .ObtenerAsync(nutricionistaId, pacienteId, dietaId);
        if (captura is not null) item = item with { Alimento = captura.Resolver(item.Alimento) };

        var resultado = new List<AlternativaItemComidaDto>();

        // ======================================
        // UNIDAD DEL ALIMENTO ORIGINAL
        // ======================================

        /*
         * Sin una relación explícita entre:
         *
         * Porcion -> gramos
         * Unidad -> gramos
         *
         * no podemos transformar cantidades
         * automáticamente.
         */

        if (item.UnidadMedida != item.Alimento.UnidadBase)
        {
            return new ResultadoDieta<List<AlternativaItemComidaDto>>
            {
                Exitoso = true,

                Datos = resultado,

                TipoError = TipoErrorDieta.Ninguno,
            };
        }

        var alternativas = await ConsultarAlternativas(
            nutricionistaId, itemId, item.AlimentoId, incluirInactivas
        ).ToListAsync();

        foreach (var fila in alternativas)
        {
            var alternativa = captura is not null && captura.Alternativas.TryGetValue(fila.Id, out var copia)
                ? fila with { Alimento = captura.Resolver(fila.Alimento), Criterio = copia.Criterio, NombreGrupo = copia.NombreGrupo }
                : fila;
            if (!Enum.IsDefined(alternativa.Criterio))
            {
                continue;
            }

            var errorCalculo = ValidarCalculoAutomatico(
                item.Alimento, alternativa.Alimento, alternativa.Criterio, item.Cantidad
            );

            if (errorCalculo is not null)
            {
                /*
                 * No queremos romper todo el listado
                 * porque un único alimento tenga
                 * información nutricional incompleta.
                 *
                 * Simplemente no ofrecemos esa
                 * alternativa.
                 */

                continue;
            }

            // ==================================
            // CALCULAR
            // ==================================

            resultado.Add(
                CrearDto(
                    alternativa.Id,
                    item.Alimento,
                    alternativa.Alimento,
                    alternativa.GrupoEquivalenciaId,
                    alternativa.NombreGrupo,
                    item.Cantidad,
                    alternativa.Criterio,
                    alternativa.Activa
                )
            );
        }

        return new ResultadoDieta<List<AlternativaItemComidaDto>>
        {
            Exitoso = true,

            Datos = resultado.OrderBy(a => a.Alimento).ToList(),

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    internal sealed record AlternativaListado(
        int Id, bool Activa, Alimento Alimento, int GrupoEquivalenciaId,
        string NombreGrupo, CriterioEquivalencia Criterio
    );

    internal IQueryable<AlternativaListado> ConsultarAlternativas(
        int nutricionistaId, int itemId, int alimentoOrigenId, bool incluirInactivas
    )
    {
        // Incluir alternativas inactivas no habilita alimentos, grupos ni membresías inactivos.
        return _context.AlternativasItemsComidas.AsNoTracking()
            .Where(a =>
                a.ItemOpcionComidaId == itemId
                && (incluirInactivas || a.Activa)
                && a.AlimentoId != alimentoOrigenId
                && a.Alimento.NutricionistaId == nutricionistaId && a.Alimento.Activo
                && a.GrupoEquivalencia.NutricionistaId == nutricionistaId && a.GrupoEquivalencia.Activo
                && a.GrupoEquivalencia.Equivalencias.Any(e => e.Activa && e.AlimentoId == alimentoOrigenId)
                && a.GrupoEquivalencia.Equivalencias.Any(e => e.Activa && e.AlimentoId == a.AlimentoId)
            )
            .Select(a => new AlternativaListado(
                a.Id, a.Activa, a.Alimento, a.GrupoEquivalenciaId,
                a.GrupoEquivalencia.Nombre, a.GrupoEquivalencia.Criterio
            ));
    }

    // ==========================================
    // ACTIVAR / DESACTIVAR
    // ==========================================

    private async Task<ResultadoDieta<bool>> CambiarEstadoInternoAsync(
        SnapshotNutricionalDieta? captura,
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId,
        int seccionId,
        int opcionId,
        int itemId,
        int alternativaId,
        bool activa
    )
    {
        if (activa)
            await ContenidoDietaActiva.BloquearCatalogoAsync(_context, nutricionistaId);

        var item = await ObtenerItemAsync(
            nutricionistaId,
            pacienteId,
            dietaId,
            comidaId,
            seccionId,
            opcionId,
            itemId
        );

        if (item is null)
        {
            return Error<bool>("Ítem no encontrado.", TipoErrorDieta.NoEncontrado);
        }

        if (item.EstadoDieta == EstadoDieta.Archivada)
        {
            return Error<bool>(
                "No se puede modificar una dieta archivada.",
                TipoErrorDieta.Validacion
            );
        }

        var alternativa = await _context
            .AlternativasItemsComidas.Include(a => a.Alimento)
            .Include(a => a.GrupoEquivalencia)
            .FirstOrDefaultAsync(a =>
                a.Id == alternativaId
                && a.ItemOpcionComidaId == itemId
                && a.Alimento.NutricionistaId == nutricionistaId
                && a.GrupoEquivalencia.NutricionistaId == nutricionistaId
            );

        if (alternativa is null)
        {
            return Error<bool>("Alternativa no encontrada.", TipoErrorDieta.NoEncontrado);
        }

        // ======================================
        // VALIDACIONES DE REACTIVACIÓN
        // ======================================

        if (activa)
        {
            if (alternativa.AlimentoId == item.AlimentoId)
            {
                return Error<bool>(
                    "El alimento alternativo no puede ser el mismo que el alimento original.",
                    TipoErrorDieta.Validacion
                );
            }

            if (!alternativa.Alimento.Activo)
            {
                return Error<bool>(
                    "El alimento alternativo se encuentra inactivo.",
                    TipoErrorDieta.Validacion
                );
            }

            if (!alternativa.GrupoEquivalencia.Activo)
            {
                return Error<bool>(
                    "El grupo de equivalencias se encuentra inactivo.",
                    TipoErrorDieta.Validacion
                );
            }

            if (item.UnidadMedida != item.Alimento.UnidadBase)
            {
                return Error<bool>(
                    "La unidad del alimento original no permite calcular equivalencias.",
                    TipoErrorDieta.Validacion
                );
            }

            var alimentosDelGrupo = await _context
                .EquivalenciasAlimentos.AsNoTracking()
                .Where(e =>
                    e.GrupoEquivalenciaId == alternativa.GrupoEquivalenciaId
                    && e.Activa
                    && (e.AlimentoId == item.AlimentoId || e.AlimentoId == alternativa.AlimentoId)
                )
                .Select(e => e.AlimentoId)
                .Distinct()
                .ToListAsync();

            if (
                !alimentosDelGrupo.Contains(item.AlimentoId)
                || !alimentosDelGrupo.Contains(alternativa.AlimentoId)
            )
            {
                return Error<bool>(
                    "Los alimentos ya no pertenecen al grupo de equivalencias seleccionado.",
                    TipoErrorDieta.Validacion
                );
            }

            var errorCalculo = ValidarCalculoAutomatico(
                captura?.Resolver(item.Alimento) ?? item.Alimento,
                captura?.Resolver(alternativa.Alimento) ?? alternativa.Alimento,
                captura?.Criterio(alternativa.Id, alternativa.GrupoEquivalencia) ?? alternativa.GrupoEquivalencia.Criterio,
                item.Cantidad);

            if (errorCalculo is not null)
            {
                return Error<bool>(errorCalculo, TipoErrorDieta.Validacion);
            }
        }

        // ======================================
        // ACTUALIZAR ESTADO
        // ======================================

        alternativa.Activa = activa;

        await _context.SaveChangesAsync();

        return new ResultadoDieta<bool>
        {
            Exitoso = true,

            Datos = true,

            TipoError = TipoErrorDieta.Ninguno,
        };
    }

    // ==========================================
    // OBTENER ITEM + OWNERSHIP COMPLETO
    // ==========================================

    private sealed record ItemAlternativas(
        int AlimentoId, Alimento Alimento, decimal Cantidad, UnidadMedida UnidadMedida, EstadoDieta EstadoDieta
    );

    private Task<ItemAlternativas?> ObtenerItemAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId,
        int seccionId,
        int opcionId,
        int itemId
    )
    {
        return _context.ItemsOpcionesComidas.AsNoTracking()
            .Where(i =>
                i.Id == itemId
                && i.OpcionSeccionComidaId == opcionId
                && i.OpcionSeccionComida.SeccionComidaId == seccionId
                && i.OpcionSeccionComida.SeccionComida.ComidaId == comidaId
                && i.OpcionSeccionComida.SeccionComida.Comida.DietaId == dietaId
                && i.OpcionSeccionComida.SeccionComida.Comida.Dieta.PacienteId == pacienteId
                && i.OpcionSeccionComida.SeccionComida.Comida.Dieta.Paciente.NutricionistaId
                    == nutricionistaId
                && i.Alimento.NutricionistaId == nutricionistaId
            )
            .Select(i => new ItemAlternativas(
                i.AlimentoId, i.Alimento, i.Cantidad, i.UnidadMedida,
                i.OpcionSeccionComida.SeccionComida.Comida.Dieta.Estado
            ))
            .FirstOrDefaultAsync();
    }

    // ==========================================
    // VALIDAR CÁLCULO AUTOMÁTICO
    // ==========================================

    private static string? ValidarCalculoAutomatico(
     Alimento alimentoOrigen,
     Alimento alimentoDestino,
     CriterioEquivalencia criterio,
     decimal cantidadOrigen
 )
    {
        if (cantidadOrigen <= 0)
        {
            return "La cantidad del alimento original debe ser mayor a cero.";
        }

        if (!alimentoOrigen.Activo)
        {
            return $"El alimento '{alimentoOrigen.Nombre}' se encuentra inactivo.";
        }

        return ValidarConversion(alimentoOrigen, alimentoDestino, criterio, cantidadOrigen);
    }

    internal static string? ValidarConversion(
        Alimento alimentoOrigen, Alimento alimentoDestino, CriterioEquivalencia criterio, decimal cantidadOrigen)
    {
        if (!Enum.IsDefined(criterio))
        {
            return "El criterio de equivalencia no es válido.";
        }

        if (alimentoOrigen.CantidadBase <= 0)
        {
            return $"El alimento '{alimentoOrigen.Nombre}' no posee una cantidad base válida.";
        }

        if (alimentoDestino.CantidadBase <= 0)
        {
            return $"El alimento '{alimentoDestino.Nombre}' no posee una cantidad base válida.";
        }

        var valorOrigen = CalculadoraEquivalencias
            .ObtenerValorCriterio(alimentoOrigen, criterio);

        var valorDestino = CalculadoraEquivalencias
            .ObtenerValorCriterio(alimentoDestino, criterio);

        if (!valorOrigen.HasValue || valorOrigen.Value <= 0)
        {
            return $"El alimento '{alimentoOrigen.Nombre}' no posee un valor válido de {criterio}.";
        }

        if (!valorDestino.HasValue || valorDestino.Value <= 0)
        {
            return $"El alimento '{alimentoDestino.Nombre}' no posee un valor válido de {criterio}.";
        }

        var cantidadCalculada =
            CalculadoraEquivalencias.CalcularCantidadDestino(
                cantidadOrigen,
                alimentoOrigen,
                alimentoDestino,
                criterio
            );

        if (cantidadCalculada <= 0)
        {
            return "La cantidad equivalente calculada es demasiado pequeña.";
        }

        return null;
    }

    public Task<ResultadoDieta<AlternativaItemComidaDto>> AgregarAsync(
    int nutricionistaId,
    int pacienteId,
    int dietaId,
    int comidaId,
    int seccionId,
    int opcionId,
    int itemId,
    AgregarAlternativaItemComidaDto dto
)
    {
        return ConcurrenciaDietaPaciente.EjecutarCambioContenidoAsync(
            _context,
            nutricionistaId,
            pacienteId,
            dietaId,
            "Ítem no encontrado.",
            captura => AgregarInternaAsync(
                captura,
                nutricionistaId,
                pacienteId,
                dietaId,
                comidaId,
                seccionId,
                opcionId,
                itemId,
                dto
            )
        );
    }

    public Task<ResultadoDieta<bool>> CambiarEstadoAsync(
        int nutricionistaId,
        int pacienteId,
        int dietaId,
        int comidaId,
        int seccionId,
        int opcionId,
        int itemId,
        int alternativaId,
        bool activa
    )
    {
        return ConcurrenciaDietaPaciente.EjecutarCambioContenidoAsync(
            _context,
            nutricionistaId,
            pacienteId,
            dietaId,
            "Ítem no encontrado.",
            captura => CambiarEstadoInternoAsync(
                captura,
                nutricionistaId,
                pacienteId,
                dietaId,
                comidaId,
                seccionId,
                opcionId,
                itemId,
                alternativaId,
                activa
            )
        );
    }



    // ==========================================
    // CÁLCULO DE ALTERNATIVA
    // ==========================================

    private static AlternativaItemComidaDto CrearDto(
        int id,
        Alimento alimentoOrigen,
        Alimento alimentoDestino,
        int grupoId,
        string grupo,
        decimal cantidadOriginal,
        CriterioEquivalencia criterio,
        bool activa
    )
    {
        /*
         * Ya NO utilizamos:
         *
         * CantidadEquivalenteOrigen
         * CantidadEquivalenteDestino
         *
         * El cálculo sale directamente de:
         *
         * cantidad original
         * +
         * información nutricional del origen
         * +
         * información nutricional del destino
         * +
         * criterio del grupo.
         */

        var cantidadCalculada = CalculadoraEquivalencias.CalcularCantidadDestino(
            cantidadOriginal,
            alimentoOrigen,
            alimentoDestino,
            criterio
        );

        /*
         * Como la cantidad calculada queda expresada
         * en la UnidadBase del alimento destino,
         * podemos calcular automáticamente también
         * sus calorías y macronutrientes.
         */

        var resultadoNutricional = CalculadoraNutricional.Calcular(
            cantidadCalculada,
            alimentoDestino.CantidadBase,
            alimentoDestino.Calorias,
            alimentoDestino.Proteinas,
            alimentoDestino.Carbohidratos,
            alimentoDestino.Grasas
        );

        var nutricion = new NutricionCalculadaDto
        {
            Calorias = resultadoNutricional.Calorias,

            Proteinas = resultadoNutricional.Proteinas,

            Carbohidratos = resultadoNutricional.Carbohidratos,

            Grasas = resultadoNutricional.Grasas,
        };

        return new AlternativaItemComidaDto
        {
            Id = id,

            AlimentoId = alimentoDestino.Id,

            Alimento = alimentoDestino.Nombre,

            GrupoEquivalenciaId = grupoId,

            GrupoEquivalencia = grupo,

            CantidadCalculada = cantidadCalculada,

            UnidadMedida = alimentoDestino.UnidadBase.ToString(),

            Activa = activa,

            Nutricion = nutricion,
        };
    }

    // ==========================================
    // ERROR
    // ==========================================

    private static ResultadoDieta<T> Error<T>(string mensaje, TipoErrorDieta tipo)
    {
        return new ResultadoDieta<T>
        {
            Exitoso = false,

            Error = mensaje,

            TipoError = tipo,
        };
    }
}
