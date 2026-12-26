using System.Data.Common;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NutriApi.Services.RegistroDiario;
using NutriApi.DTOs.Dietas;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Dietas;

namespace NutriApi.Services.Dietas;

public partial class DietaService
{
    public async Task<ResultadoEdicionDieta<DietaEditorDto>> GuardarEditorAsync(
        int nutricionistaId,
        int pacienteId,
        int? dietaId,
        GuardarDietaEditorDto dto,
        string? revision,
        CancellationToken cancellationToken = default
    )
    {
        var error = CambiosDietaEditor.ValidarColecciones(dto);
        if (error is not null)
        {
            return new(null, TipoErrorDieta.Validacion, [error]);
        }

        var alimentosSolicitados = CambiosDietaEditor.ObtenerAlimentosSolicitados(dto);
        var commitIniciado = false;
        ResultadoEdicionDieta<DietaEditorDto>? confirmado = null;
        var estrategia = _context.Database.CreateExecutionStrategy();

        try
        {
            return await estrategia.ExecuteAsync(async token =>
            {
                if (commitIniciado)
                {
                    return confirmado ?? GuardadoEditorIncierto();
                }

                _context.ChangeTracker.Clear();
                if (!await PacienteDelEditorExisteAsync(nutricionistaId, pacienteId, token))
                {
                    return EditorNoEncontrado<DietaEditorDto>();
                }

                if (!_context.Database.IsRelational())
                {
                    return await GuardarContenidoEditorAsync(
                        nutricionistaId, pacienteId, dietaId, dto, revision, alimentosSolicitados, token
                    );
                }

                await using var transaccion = await _context.Database.BeginTransactionAsync(token);
                await ConcurrenciaDietaPaciente.BloquearPacienteAsync(_context, pacienteId, token);

                var resultado = await GuardarContenidoEditorAsync(
                    nutricionistaId, pacienteId, dietaId, dto, revision, alimentosSolicitados, token
                );
                if (resultado.Datos is null)
                {
                    return resultado;
                }

                // Un fallo al confirmar puede significar que el servidor ya guardó la dieta.
                commitIniciado = true;
                await transaccion.CommitAsync(token);
                confirmado = resultado;
                return resultado;
            }, cancellationToken);
        }
        catch (DbUpdateException ex) when (ConcurrenciaDietaPaciente.EsVersionDuplicada(ex))
        {
            return ResultadoEdicionDieta<DietaEditorDto>.Fallo(
                TipoErrorDieta.Conflicto, "VersionOcupada", "dieta", "Volvé a consultar las dietas del paciente."
            );
        }
        catch (Exception ex) when (commitIniciado && (ex is DbException or TimeoutException
            or Microsoft.EntityFrameworkCore.Storage.RetryLimitExceededException))
        {
            return confirmado ?? GuardadoEditorIncierto();
        }
    }

    private async Task<ResultadoEdicionDieta<DietaEditorDto>> GuardarContenidoEditorAsync(
        int nutricionistaId,
        int pacienteId,
        int? dietaId,
        GuardarDietaEditorDto dto,
        string? revision,
        int[] alimentosSolicitados,
        CancellationToken token
    )
    {
        if (_context.Database.IsRelational())
        {
            await ContenidoDietaActiva.BloquearCatalogoAsync(_context, nutricionistaId, token);
            await BloquearAlimentosDelEditorAsync(
                nutricionistaId, pacienteId, dietaId, alimentosSolicitados, token
            );
        }

        Dieta? original = null;
        SnapshotNutricionalDieta? captura = null;
        if (dietaId is int id)
        {
            original = await ConsultarDietaEditor(nutricionistaId, pacienteId, id).FirstOrDefaultAsync(token);
            var error = ValidarDietaEditor<DietaEditorDto>(original, nutricionistaId);
            if (error?.TipoError == TipoErrorDieta.NoEncontrado)
            {
                return error;
            }

            captura = await _instantaneas.ObtenerAsync(nutricionistaId, pacienteId, id, token);
            if (!string.Equals(revision, ProyectarEditor(original!, captura).ETag, StringComparison.Ordinal))
            {
                return ResultadoEdicionDieta<DietaEditorDto>.Fallo(
                    TipoErrorDieta.PrecondicionFallida, "RevisionVencida", "dieta",
                    "La dieta o su catálogo cambiaron. Volvé a cargar el editor."
                );
            }

            if (error is not null)
            {
                return error;
            }
        }
        else if (!await PacienteDelEditorExisteAsync(nutricionistaId, pacienteId, token))
        {
            return EditorNoEncontrado<DietaEditorDto>();
        }

        var catalogo = await CompletarCatalogoEditorAsync(original, nutricionistaId, alimentosSolicitados, token);
        var (operacion, errorOperacion) = PlanificacionNutricionalEditor.LeerOperacion(dto);
        if (errorOperacion is not null) return RechazarCambiosEditor<DietaEditorDto>([errorOperacion]);

        var reemplazar = operacion == PlanificacionNutricionalEditor.Operacion.Reemplazar;
        var cambios = new CambiosDietaEditor(previsualizacion: false, vincularPlanificacion: reemplazar,
            conservarObjetivosOmitidos: reemplazar || original?.PlanificacionNutricional is not null);
        var candidato = cambios.Preparar(dto, original, CatalogoEditor(catalogo, captura));
        if (cambios.Errores.Count > 0)
        {
            return RechazarCambiosEditor<DietaEditorDto>(cambios.Errores);
        }

        // Los menús e ítems presentes ya fueron validados por CambiosDietaEditor.
        if (original?.Estado == EstadoDieta.Activa && candidato.Comidas.Count == 0)
            return RechazarCambiosEditor<DietaEditorDto>([new("DietaActivaSinContenido", "comidas", ContenidoDietaActiva.Mensaje)]);

        var eliminaciones = ObtenerEliminacionesEditor(original, candidato);
        if (!ConfirmacionesCoinciden(dto.EliminacionesConfirmadas, eliminaciones))
        {
            return new(
                null,
                TipoErrorDieta.Conflicto,
                [new("ConfirmarEliminaciones", "eliminacionesConfirmadas", "Confirmá exactamente las bajas del plan.")],
                eliminaciones
            );
        }

        PlanificacionNutricionalEditor.Reemplazo? planNuevo = null;
        if (reemplazar)
        {
            var entrada = await PlanificacionNutricionalEditor.ResolverEntradaAsync(_context, pacienteId, dto, _reloj, token);
            if (entrada.Error is { } errorEntrada) return RechazarCambiosEditor<DietaEditorDto>([errorEntrada]);
            var preparado = PlanificacionNutricionalEditor.PrepararReemplazo(entrada, candidato, cambios.ComidasParaComparar,
                original?.Estado ?? EstadoDieta.Borrador, token);
            if (preparado.Errores.Count > 0) return RechazarCambiosEditor<DietaEditorDto>(preparado.Errores);
            planNuevo = preparado.Plan;
        }
        else if (operacion == PlanificacionNutricionalEditor.Operacion.Conservar && original is not null
            && PlanificacionNutricionalEditor.ValidarConservacion(original, candidato) is { } conflicto)
        {
            return ResultadoEdicionDieta<DietaEditorDto>.Fallo(TipoErrorDieta.Conflicto, "PlanificacionIncompatible",
                "planificacionNutricional", conflicto);
        }

        var dieta = original ?? new Dieta
        {
            PacienteId = pacienteId,
            Estado = EstadoDieta.Borrador,
            Version = await ConcurrenciaDietaPaciente
                .ObtenerSiguienteVersionConPacienteBloqueadoAsync(_context, pacienteId, token)
        };
        // Solo las instancias de catálogo originales pueden entrar en el grafo de EF.
        if (captura is not null)
            foreach (var item in ItemsDelEditor(candidato))
                item.Alimento = catalogo[item.AlimentoId];
        AplicarCambiosEditor(dieta, candidato);

        if (original is null)
        {
            _context.Dietas.Add(dieta);
        }

        if (planNuevo is not null)
        {
            AplicarPlanificacionEditor(dieta, planNuevo, _reloj.GetUtcNow().UtcDateTime);
        }
        else if (operacion == PlanificacionNutricionalEditor.Operacion.Quitar && dieta.PlanificacionNutricional is { } anterior)
        {
            _context.PlanificacionesNutricionalesDietas.Remove(anterior);
            dieta.PlanificacionNutricional = null;
        }

        if (!_context.ChangeTracker.HasChanges())
        {
            return new(ProyectarEditor(dieta, captura));
        }

        if (original is not null)
        {
            dieta.FechaActualizacion = DateTime.UtcNow;
        }

        await _context.SaveChangesAsync(token);
        if (dieta.Estado == EstadoDieta.Activa)
        {
            captura = captura is null
                ? await _instantaneas.CapturarAsync(nutricionistaId, pacienteId, dieta.Id, token)
                : await _instantaneas.SincronizarAsync(nutricionistaId, pacienteId, dieta.Id, captura, token);
            await VigenciasComplementos.RegistrarPlanActualAsync(_context, pacienteId, _reloj, token);
        }

        // Proyectar los valores persistidos, con la misma precisión y revisión que el próximo GET.
        var guardada = await ConsultarDietaEditor(nutricionistaId, pacienteId, dieta.Id)
            .AsNoTrackingWithIdentityResolution()
            .SingleAsync(token);
        return new(ProyectarEditor(guardada, captura));
    }

    public async Task<ResultadoEdicionDieta<PrevisualizacionDietaEditorDto>> PrevisualizarEditorAsync(
        int nutricionistaId,
        int pacienteId,
        int? dietaId,
        GuardarDietaEditorDto dto,
        CancellationToken cancellationToken = default
    )
    {
        var error = CambiosDietaEditor.ValidarColecciones(dto);
        if (error is not null)
        {
            return new(null, TipoErrorDieta.Validacion, [error]);
        }

        return _context.Database.IsRelational()
            ? await ConcurrenciaDietaPaciente.LeerInstantaneaAsync(_context, PrevisualizarAsync, cancellationToken)
            : await PrevisualizarAsync();

        async Task<ResultadoEdicionDieta<PrevisualizacionDietaEditorDto>> PrevisualizarAsync()
        {
            Dieta? original = null;
            if (dietaId is int id)
            {
                original = await ConsultarDietaEditor(nutricionistaId, pacienteId, id)
                    .AsNoTrackingWithIdentityResolution()
                    .FirstOrDefaultAsync(cancellationToken);
                var errorDestino = ValidarDietaEditor<PrevisualizacionDietaEditorDto>(original, nutricionistaId);
                if (errorDestino is not null)
                {
                    return errorDestino;
                }
            }
            else if (!await PacienteDelEditorExisteAsync(nutricionistaId, pacienteId, cancellationToken))
            {
                return EditorNoEncontrado<PrevisualizacionDietaEditorDto>();
            }

            var catalogo = await ConsultarAlimentosEditor(
                nutricionistaId, CambiosDietaEditor.ObtenerAlimentosSolicitados(dto)
            ).AsNoTracking().ToDictionaryAsync(a => a.Id, cancellationToken);

            var (_, errorOperacion) = PlanificacionNutricionalEditor.LeerOperacion(dto);
            if (errorOperacion is not null) return RechazarCambiosEditor<PrevisualizacionDietaEditorDto>([errorOperacion]);
            var cambios = new CambiosDietaEditor(previsualizacion: true, vincularPlanificacion: dto.PlanificacionNutricional is not null,
                conservarObjetivosOmitidos: dto.PlanificacionNutricional is not null || original?.PlanificacionNutricional is not null);
            var captura = original is not null
                ? await _instantaneas.ObtenerAsync(nutricionistaId, pacienteId, original.Id, cancellationToken)
                : null;
            if (captura is not null && dto.PlanificacionNutricional is not null)
                captura.ProyectarAlternativas(ItemsDelEditor(original!));
            var candidato = cambios.Preparar(dto, original, CatalogoEditor(catalogo, captura));
            if (cambios.Errores.Count > 0)
            {
                return RechazarCambiosEditor<PrevisualizacionDietaEditorDto>(cambios.Errores);
            }

            var eliminaciones = ObtenerEliminacionesEditor(original, candidato);
            var respuesta = MapeadorDietaEditor.Previsualizar(candidato, cambios.Advertencias, eliminaciones);
            if (dto.PlanificacionNutricional is null) return new(respuesta);

            var entrada = await PlanificacionNutricionalEditor.ResolverEntradaAsync(_context, pacienteId, dto, _reloj, cancellationToken);
            if (entrada.Error is { } errorEntrada) return RechazarCambiosEditor<PrevisualizacionDietaEditorDto>([errorEntrada]);
            var calculo = PlanificacionNutricionalService.Ejecutar(entrada.Solicitud!, cancellationToken);
            if (calculo.Publico.Datos is not { } datos)
            {
                return RechazarCambiosEditor<PrevisualizacionDietaEditorDto>(calculo.Publico.Errores
                    .Select(MapeadorPlanificacionNutricional.MapearErrorEditor).ToArray());
            }
            var comparacion = await PlanificacionNutricionalService.CompararCandidatoAsync(_context, nutricionistaId,
                candidato, cambios.ComidasParaComparar, calculo.Distribucion, cancellationToken);
            return new(respuesta with { PlanificacionNutricional = datos with { ComparacionMenus = comparacion } });
        }
    }

    private void AplicarPlanificacionEditor(Dieta dieta, PlanificacionNutricionalEditor.Reemplazo reemplazo, DateTime ahora)
    {
        var plan = dieta.PlanificacionNutricional;
        var nuevo = plan is null;
        plan ??= new() { Dieta = dieta, FechaCreacionUtc = ahora };
        plan.FechaActualizacionUtc = ahora;
        plan.VersionEsquema = SnapshotPlanificacionNutricional.Version;
        plan.Revision = Guid.NewGuid();
        plan.TieneDistribucion = reemplazo.TieneDistribucion;
        plan.ContenidoJson = reemplazo.ContenidoJson;
        dieta.PlanificacionNutricional = plan;

        var comidas = dieta.Comidas.Where(c => c.Id > 0).ToDictionary(c => c.Id);
        var anteriores = plan.Comidas.ToDictionary(c => c.ComidaId);
        var conservadas = reemplazo.Comidas.Where(c => c.Candidata.Id > 0).Select(c => c.Candidata.Id).ToHashSet();
        foreach (var anterior in anteriores.Values.Where(a => !conservadas.Contains(a.ComidaId)))
        {
            plan.Comidas.Remove(anterior);
            _context.PlanificacionesNutricionalesComidas.Remove(anterior);
        }

        foreach (var fila in reemplazo.Comidas)
        {
            var comida = fila.Candidata.Id == 0 ? fila.Candidata : comidas[fila.Candidata.Id];
            if (comida.Id > 0 && anteriores.TryGetValue(comida.Id, out var anterior))
            {
                anterior.ContenidoJson = fila.ContenidoJson;
                continue;
            }
            var detalle = new PlanificacionNutricionalComida { Planificacion = plan, Comida = comida, ContenidoJson = fila.ContenidoJson };
            plan.Comidas.Add(detalle);
        }
        if (nuevo) _context.PlanificacionesNutricionalesDietas.Add(plan);
    }

    private async Task BloquearAlimentosDelEditorAsync(
        int nutricionistaId, int pacienteId, int? dietaId, int[] alimentosSolicitados, CancellationToken token
    )
    {
        var ids = alimentosSolicitados;
        if (dietaId is int id)
        {
            var existentes = await _context.ItemsOpcionesComidas
                .Where(i =>
                    i.OpcionSeccionComida.SeccionComida.Comida.DietaId == id
                    && i.OpcionSeccionComida.SeccionComida.Comida.Dieta.PacienteId == pacienteId
                    && i.OpcionSeccionComida.SeccionComida.Comida.Dieta.Paciente.NutricionistaId == nutricionistaId
                )
                .Select(i => i.AlimentoId)
                .Distinct()
                .ToArrayAsync(token);
            ids = ids.Union(existentes).ToArray();
        }

        await ConcurrenciaDietaPaciente.BloquearAlimentosAsync(_context, nutricionistaId, ids, token);
    }

    private Task<bool> PacienteDelEditorExisteAsync(int nutricionistaId, int pacienteId, CancellationToken token) =>
        _context.Pacientes.AnyAsync(p => p.Id == pacienteId && p.NutricionistaId == nutricionistaId, token);

    private async Task<Dictionary<int, Alimento>> CompletarCatalogoEditorAsync(
        Dieta? original, int nutricionistaId, int[] solicitados, CancellationToken token
    )
    {
        if (solicitados.Length == 0) return [];
        if (original is null)
        {
            return await ConsultarAlimentosEditor(nutricionistaId, solicitados)
                .ToDictionaryAsync(a => a.Id, token);
        }

        // La revisión ya cargó estos alimentos bajo los bloqueos de este intento de guardado.
        var pendientes = solicitados.ToHashSet();
        var catalogo = new Dictionary<int, Alimento>(solicitados.Length);
        foreach (var item in ItemsDelEditor(original))
        {
            if (item.Alimento is { } alimento && alimento.NutricionistaId == nutricionistaId
                && pendientes.Remove(alimento.Id))
            {
                catalogo.Add(alimento.Id, alimento);
                if (pendientes.Count == 0) return catalogo;
            }
        }

        var restantes = await ConsultarAlimentosEditor(nutricionistaId, pendientes.ToArray())
            .ToListAsync(token);
        foreach (var alimento in restantes) catalogo.Add(alimento.Id, alimento);
        return catalogo;
    }

    private IQueryable<Alimento> ConsultarAlimentosEditor(int nutricionistaId, int[] ids) =>
        _context.Alimentos.Where(a => a.NutricionistaId == nutricionistaId && ids.Contains(a.Id));

    private static ResultadoEdicionDieta<T>? ValidarDietaEditor<T>(Dieta? dieta, int nutricionistaId) where T : class
    {
        if (dieta is null || TieneReferenciasDeOtroCatalogo(dieta, nutricionistaId))
        {
            return EditorNoEncontrado<T>();
        }

        if (dieta.Estado == EstadoDieta.Archivada || dieta.Comidas.Any(c => !MapeadorDietaEditor.EsCompatible(c)))
        {
            return ResultadoEdicionDieta<T>.Fallo(
                TipoErrorDieta.Conflicto, "DietaNoEditable", "dieta",
                "El estado o la estructura de la dieta impiden editarla en el editor simple."
            );
        }

        return null;
    }

    private static ResultadoEdicionDieta<T> EditorNoEncontrado<T>() where T : class =>
        ResultadoEdicionDieta<T>.Fallo(
            TipoErrorDieta.NoEncontrado, "RecursoNoEncontrado", "dieta", "Dieta o paciente no encontrado."
        );

    private static ResultadoEdicionDieta<T> RechazarCambiosEditor<T>(
        IReadOnlyList<ErrorDietaEditorDto> errores
    ) where T : class =>
        new(null, errores.Any(e => e.Codigo == "AlimentoConAlternativas")
            ? TipoErrorDieta.Conflicto
            : TipoErrorDieta.Validacion, errores);

    private static ResultadoEdicionDieta<DietaEditorDto> GuardadoEditorIncierto() =>
        ResultadoEdicionDieta<DietaEditorDto>.Fallo(
            TipoErrorDieta.GuardadoIncierto, "GuardadoIncierto", "dieta",
            "No se pudo confirmar el resultado. Consultá el listado de dietas antes de volver a guardar."
        );

    private static List<EliminacionDietaEditorDto> ObtenerEliminacionesEditor(Dieta? original, Dieta candidato)
    {
        var eliminaciones = new List<EliminacionDietaEditorDto>();
        if (original is null)
        {
            return eliminaciones;
        }

        var comidas = candidato.Comidas.Where(c => c.Id != 0).ToDictionary(c => c.Id);
        foreach (var comida in original.Comidas.OrderBy(c => c.Id))
        {
            var menusOriginales = comida.Secciones.Single().Opciones;
            if (!comidas.TryGetValue(comida.Id, out var comidaCandidata))
            {
                var alternativas = menusOriginales.Sum(m => m.Items.Sum(i => i.Alternativas.Count));
                eliminaciones.Add(new("Comida", comida.Id, alternativas));
                continue;
            }

            var menus = comidaCandidata.Secciones.Single().Opciones.Where(m => m.Id != 0).ToDictionary(m => m.Id);
            foreach (var menu in menusOriginales.OrderBy(m => m.Id))
            {
                if (!menus.TryGetValue(menu.Id, out var menuCandidato))
                {
                    eliminaciones.Add(new("Menu", menu.Id, menu.Items.Sum(i => i.Alternativas.Count)));
                    continue;
                }

                var ids = menuCandidato.Items.Select(i => i.Id).ToHashSet();
                foreach (var item in menu.Items.Where(i => !ids.Contains(i.Id)).OrderBy(i => i.Id))
                {
                    eliminaciones.Add(new("Item", item.Id, item.Alternativas.Count));
                }
            }
        }

        return eliminaciones;
    }

    private static bool ConfirmacionesCoinciden(
        IReadOnlyList<ConfirmarEliminacionDietaEditorDto?>? confirmaciones,
        IReadOnlyList<EliminacionDietaEditorDto> requeridas
    )
    {
        confirmaciones ??= [];
        if (confirmaciones.Count != requeridas.Count || confirmaciones.Any(e => e is null))
        {
            return false;
        }

        var claves = confirmaciones.Select(e => (e!.Tipo, e.Id)).ToHashSet();
        return requeridas.All(e => claves.Contains((e.Tipo, e.Id)));
    }

    private void AplicarCambiosEditor(Dieta actual, Dieta candidato)
    {
        actual.Nombre = candidato.Nombre;
        actual.Descripcion = candidato.Descripcion;
        actual.FechaInicio = candidato.FechaInicio;
        actual.FechaFin = candidato.FechaFin;
        actual.ObservacionesGenerales = candidato.ObservacionesGenerales;
        actual.ObjetivoCalorias = candidato.ObjetivoCalorias;
        actual.ObjetivoProteinas = candidato.ObjetivoProteinas;
        actual.ObjetivoCarbohidratos = candidato.ObjetivoCarbohidratos;
        actual.ObjetivoGrasas = candidato.ObjetivoGrasas;
        foreach (var nueva in candidato.Comidas.Where(c => c.Id == 0))
        {
            nueva.Dieta = actual;
            nueva.DietaId = actual.Id;
        }
        Sincronizar(actual.Comidas, candidato.Comidas, c => c.Id, AplicarCambiosComidaEditor);
    }

    private void AplicarCambiosComidaEditor(Comida actual, Comida candidato)
    {
        actual.Tipo = candidato.Tipo;
        actual.Orden = candidato.Orden;
        actual.Nombre = candidato.Nombre;
        actual.Observaciones = candidato.Observaciones;
        actual.ObjetivoCalorias = candidato.ObjetivoCalorias;
        actual.ObjetivoProteinas = candidato.ObjetivoProteinas;
        actual.ObjetivoCarbohidratos = candidato.ObjetivoCarbohidratos;
        actual.ObjetivoGrasas = candidato.ObjetivoGrasas;
        Sincronizar(
            actual.Secciones.Single().Opciones, candidato.Secciones.Single().Opciones,
            o => o.Id, AplicarCambiosMenuEditor
        );
    }

    private void AplicarCambiosMenuEditor(OpcionSeccionComida actual, OpcionSeccionComida candidato)
    {
        actual.Nombre = candidato.Nombre;
        actual.Orden = candidato.Orden;
        actual.Observaciones = candidato.Observaciones;
        actual.EsPredeterminada = candidato.EsPredeterminada;
        Sincronizar(actual.Items, candidato.Items, i => i.Id, AplicarCambiosItemEditor);
    }

    private static void AplicarCambiosItemEditor(ItemOpcionComida actual, ItemOpcionComida candidato)
    {
        actual.AlimentoId = candidato.AlimentoId;
        actual.Alimento = candidato.Alimento;
        actual.Cantidad = candidato.Cantidad;
        actual.UnidadMedida = candidato.UnidadMedida;
        actual.Orden = candidato.Orden;
        actual.Indicaciones = candidato.Indicaciones;
    }

    private void Sincronizar<T>(
        ICollection<T> actuales,
        ICollection<T> candidatos,
        Func<T, int> id,
        Action<T, T> aplicar
    ) where T : class
    {
        var existentes = actuales.ToDictionary(id);
        var conservar = candidatos.Select(id).ToHashSet();

        foreach (var (clave, actual) in existentes)
        {
            if (!conservar.Contains(clave))
            {
                actuales.Remove(actual);
                _context.Remove(actual);
            }
        }

        foreach (var candidato in candidatos)
        {
            if (id(candidato) == 0)
            {
                actuales.Add(candidato);
            }
            else
            {
                aplicar(existentes[id(candidato)], candidato);
            }
        }
    }

    private static IReadOnlyDictionary<int, Alimento> CatalogoEditor(
        IReadOnlyDictionary<int, Alimento> catalogo, SnapshotNutricionalDieta? captura) =>
        captura is null ? catalogo : catalogo.ToDictionary(a => a.Key, a => captura.Resolver(a.Value));

    private static DietaEditorDto ProyectarEditor(Dieta dieta, SnapshotNutricionalDieta? captura)
    {
        return captura is null ? MapearRevision(dieta)
            : captura.Proyectar(ItemsDelEditor(dieta), () => MapearRevision(dieta));
    }

    private static DietaEditorDto MapearRevision(Dieta dieta)
    {
        var dto = MapeadorDietaEditor.Mapear(dieta, MapearDetalle(dieta, dieta.Comidas.Count)) with
        {
            PlanificacionNutricional = SnapshotPlanificacionNutricional.Proyectar(dieta.PlanificacionNutricional)
        };
        var secciones = dieta.Comidas.SelectMany(c => c.Secciones)
            .OrderBy(s => s.Id)
            .Select(s => new { s.Id, s.ComidaId, s.Nombre, s.Tipo, s.Orden, s.Observaciones });
        var catalogo = ItemsDelEditor(dieta).Select(i => i.Alimento)
            .Where(a => a is not null)
            .DistinctBy(a => a.Id)
            .OrderBy(a => a.Id)
            .Select(a => new
            {
                a.Id, a.Nombre, a.Activo, a.CantidadBase, a.UnidadBase,
                a.Calorias, a.Proteinas, a.Carbohidratos, a.Grasas
            });
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new { dto, secciones, catalogo });
        return dto with { ETag = $"\"{Convert.ToHexString(SHA256.HashData(bytes))}\"" };
    }
}
