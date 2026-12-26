using Microsoft.EntityFrameworkCore;
using NutriApp.Data;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;
using NutriApp.Enums.Alimentos;
using NutriApp.Models.Dietas;

namespace NutriApi.Services.Dietas;

internal sealed class SnapshotNutricionalInvalidoException() : InvalidOperationException(
    "La instantánea nutricional de la dieta está incompleta o es incompatible.");

internal sealed record SnapshotNutricionalDieta(
    int DietaId,
    IReadOnlyDictionary<int, DietaAlimentoSnapshot> Alimentos,
    IReadOnlyDictionary<int, DietaAlternativaSnapshot> Alternativas)
{
    // Nunca adjuntar esta copia al DbContext. La disponibilidad y la propiedad siguen vigentes.
    internal Alimento Resolver(Alimento actual) =>
        !Alimentos.TryGetValue(actual.Id, out var copia) ? actual : new Alimento
        {
            Id = actual.Id, NutricionistaId = actual.NutricionistaId, Activo = actual.Activo,
            CategoriaAlimentoId = actual.CategoriaAlimentoId, GrupoNutricionalId = actual.GrupoNutricionalId,
            Nombre = copia.Nombre, CantidadBase = copia.CantidadBase, UnidadBase = copia.UnidadBase,
            Calorias = copia.Calorias, Proteinas = copia.Proteinas,
            Carbohidratos = copia.Carbohidratos, Grasas = copia.Grasas
        };

    internal CriterioEquivalencia Criterio(int alternativaId, GrupoEquivalencia grupo) =>
        Alternativas.TryGetValue(alternativaId, out var copia) && copia.GrupoEquivalenciaId == grupo.Id
            ? copia.Criterio : grupo.Criterio;

    // Solo para grafos sin seguimiento del portal y de la previsualización.
    internal void ProyectarAlternativas(IEnumerable<ItemOpcionComida> items)
    {
        foreach (var alternativa in items.SelectMany(i => i.Alternativas))
        {
            if (alternativa.Alimento is { } destino)
                alternativa.Alimento = Resolver(destino);
            if (alternativa.GrupoEquivalencia is not { } grupo) continue;
            var copia = Alternativas[alternativa.Id];
            alternativa.GrupoEquivalencia = new GrupoEquivalencia
            {
                Id = grupo.Id, NutricionistaId = grupo.NutricionistaId, Activo = grupo.Activo,
                Nombre = copia.NombreGrupo, Criterio = copia.Criterio
            };
        }
    }

    // Proyección sincrónica: nunca entregar a EF las copias usadas por las calculadoras.
    internal T Proyectar<T>(IEnumerable<ItemOpcionComida> items, Func<T> mapear)
    {
        var originales = items.Select(i => (Item: i, i.Alimento)).ToArray();
        try
        {
            foreach (var (item, alimento) in originales)
                item.Alimento = Resolver(alimento);
            return mapear();
        }
        finally
        {
            foreach (var (item, alimento) in originales) item.Alimento = alimento;
        }
    }
}

internal sealed class SnapshotNutricionalDietaService(NutriAppDbContext db, TimeProvider reloj)
{
    internal const int Version = 1;

    internal async Task<SnapshotNutricionalDieta?> AntesDeEditarAsync(
        int nutricionistaId, int pacienteId, int dietaId, CancellationToken token = default)
    {
        var dieta = await ConsultarDieta(nutricionistaId, pacienteId, dietaId)
            .Where(d => d.Estado == EstadoDieta.Activa).SingleOrDefaultAsync(token);
        if (dieta is null) return null;
        if (dieta.VersionSnapshotNutricional != Version) throw Incompleta();
        return await CapturarAsync(nutricionistaId, pacienteId, dietaId, token);
    }

    // La operación de dieta debe haber persistido los IDs dentro de su transacción.
    // Este servicio nunca confirma la transacción del llamador.
    internal Task<SnapshotNutricionalDieta> CapturarAsync(
        int nutricionistaId, int pacienteId, int dietaId, CancellationToken token = default) =>
        GuardarAsync(nutricionistaId, pacienteId, dietaId, null, token);

    // Validar todos los menús antes de retirar la dieta vigente. La activación persiste las filas.
    internal Task<SnapshotNutricionalDieta> PrepararActivacionAsync(
        int nutricionistaId, int pacienteId, int dietaId, CancellationToken token) =>
        GuardarAsync(nutricionistaId, pacienteId, dietaId, null, token, prepararActivacion: true);

    // La lectura validada anterior permite distinguir altas reales de capturas perdidas.
    internal Task<SnapshotNutricionalDieta> SincronizarAsync(
        int nutricionistaId, int pacienteId, int dietaId, SnapshotNutricionalDieta anterior,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(anterior);
        if (anterior.DietaId != dietaId) throw new ArgumentException("La captura corresponde a otra dieta.");
        return GuardarAsync(nutricionistaId, pacienteId, dietaId, anterior, token);
    }

    internal Task<SnapshotNutricionalDieta?> ObtenerAsync(
        int nutricionistaId, int pacienteId, int dietaId, CancellationToken token = default,
        bool permitirDietaAusente = false)
    {
        async Task<SnapshotNutricionalDieta?> LeerAsync()
        {
            var dieta = await ConsultarDieta(nutricionistaId, pacienteId, dietaId)
                .AsNoTracking().SingleOrDefaultAsync(token);
            if (dieta is null) return permitirDietaAusente ? null : throw NoEncontrada();
            if (dieta.Estado == EstadoDieta.Borrador && dieta.VersionSnapshotNutricional is null)
                return null;
            if (dieta.Estado is not (EstadoDieta.Activa or EstadoDieta.Archivada)
                || dieta.VersionSnapshotNutricional != Version) throw Incompleta();
            var referencias = await ReferenciasAsync(dietaId, token);
            var captura = await LeerFilasAsync(dietaId, token);
            ValidarIntegridad(dieta, referencias, captura);
            return captura;
        }

        return ConcurrenciaDietaPaciente.LeerInstantaneaAsync(db, LeerAsync, token);
    }

    private async Task<SnapshotNutricionalDieta> GuardarAsync(
        int nutricionistaId, int pacienteId, int dietaId, SnapshotNutricionalDieta? anterior, CancellationToken token,
        bool prepararActivacion = false)
    {
        token.ThrowIfCancellationRequested();
        if (db.Database.IsRelational())
        {
            await ConcurrenciaDietaPaciente.BloquearPacienteAsync(db, pacienteId, token);
            await ContenidoDietaActiva.BloquearCatalogoAsync(db, nutricionistaId, token);
        }

        var dieta = await ConsultarDieta(nutricionistaId, pacienteId, dietaId)
            .SingleOrDefaultAsync(token) ?? throw NoEncontrada();
        if (prepararActivacion && (dieta.Estado != EstadoDieta.Borrador || dieta.VersionSnapshotNutricional.HasValue))
            throw Incompleta();
        if (!prepararActivacion && dieta.Estado is not (EstadoDieta.Activa or EstadoDieta.Archivada))
            throw new InvalidOperationException("Los borradores utilizan el catálogo vigente.");

        var referencias = await ReferenciasAsync(dietaId, token);
        if (prepararActivacion && referencias.Principales.Length == 0) throw Incompleta();
        var guardada = await LeerFilasAsync(dietaId, token, seguimiento: true);
        if (anterior is null && dieta.VersionSnapshotNutricional is not null)
        {
            ValidarIntegridad(dieta, referencias, guardada);
            return guardada;
        }
        if (anterior is null && (guardada.Alimentos.Count != 0 || guardada.Alternativas.Count != 0))
            throw Incompleta();
        if (anterior is not null && (dieta.VersionSnapshotNutricional != Version || dieta.Estado != EstadoDieta.Activa))
            throw Incompleta();

        var ahora = reloj.GetUtcNow().UtcDateTime;
        var alimentos = guardada.Alimentos.Where(x => referencias.Alimentos.Contains(x.Key))
            .ToDictionary(x => x.Key, x => x.Value);
        var nuevos = referencias.Alimentos.Except(alimentos.Keys).ToArray();
        if (anterior is not null && nuevos.Any(anterior.Alimentos.ContainsKey)) throw Incompleta();
        if (nuevos.Length > 0)
        {
            var altas = await db.Alimentos.AsNoTracking()
                .Where(a => a.NutricionistaId == nutricionistaId && nuevos.Contains(a.Id))
                .Select(a => new DietaAlimentoSnapshot
                {
                    DietaId = dietaId, AlimentoId = a.Id, Nombre = a.Nombre,
                    CantidadBase = a.CantidadBase, UnidadBase = a.UnidadBase,
                    Calorias = a.Calorias, Proteinas = a.Proteinas, Carbohidratos = a.Carbohidratos, Grasas = a.Grasas,
                    FechaCapturaUtc = ahora, OrigenCaptura = OrigenCapturaNutricional.Original, VersionEsquema = Version
                }).ToListAsync(token);
            foreach (var alta in altas) alimentos.Add(alta.AlimentoId, alta);
        }

        var alternativas = new Dictionary<int, DietaAlternativaSnapshot>();
        var capturarGrupo = new List<Alternativa>();
        foreach (var a in referencias.Alternativas)
        {
            if (!guardada.Alternativas.TryGetValue(a.Id, out var previa))
            {
                if (anterior?.Alternativas.ContainsKey(a.Id) == true) throw Incompleta();
                capturarGrupo.Add(a);
            }
            else if (a.Grupo != previa.GrupoEquivalenciaId)
            {
                // Reactivar con otro grupo es una elección explícita del profesional.
                capturarGrupo.Add(a);
            }
            else if (a.Origen != previa.AlimentoOrigenId || a.Destino != previa.AlimentoDestinoId)
            {
                // Una sustitución cambia el vínculo, no la composición ni el criterio histórico.
                alternativas.Add(a.Id, new DietaAlternativaSnapshot
                {
                    DietaId = dietaId, AlternativaItemComidaId = a.Id, AlimentoOrigenId = a.Origen,
                    AlimentoDestinoId = a.Destino, GrupoEquivalenciaId = previa.GrupoEquivalenciaId,
                    NombreGrupo = previa.NombreGrupo, Criterio = previa.Criterio,
                    FechaCapturaUtc = previa.FechaCapturaUtc, OrigenCaptura = previa.OrigenCaptura,
                    VersionEsquema = previa.VersionEsquema
                });
            }
            else alternativas.Add(a.Id, previa);
        }
        if (capturarGrupo.Count > 0)
        {
            var ids = capturarGrupo.Select(a => a.Grupo).Distinct().ToArray();
            var grupos = await db.GruposEquivalencias.AsNoTracking()
                .Where(g => g.NutricionistaId == nutricionistaId && ids.Contains(g.Id))
                .Select(g => new { g.Id, g.Nombre, g.Criterio }).ToDictionaryAsync(g => g.Id, token);
            foreach (var a in capturarGrupo)
            {
                if (!grupos.TryGetValue(a.Grupo, out var grupo)) throw Incompleta();
                alternativas.Add(a.Id, new DietaAlternativaSnapshot
                {
                    DietaId = dietaId, AlternativaItemComidaId = a.Id, AlimentoOrigenId = a.Origen,
                    AlimentoDestinoId = a.Destino, GrupoEquivalenciaId = grupo.Id,
                    NombreGrupo = grupo.Nombre, Criterio = grupo.Criterio,
                    FechaCapturaUtc = ahora, OrigenCaptura = OrigenCapturaNutricional.Original, VersionEsquema = Version
                });
            }
        }
        var resultado = new SnapshotNutricionalDieta(dietaId, alimentos, alternativas);
        ValidarIntegridad(dieta, referencias, resultado, primeraCaptura: anterior is null);
        db.DietasAlimentosSnapshot.AddRange(nuevos.Select(id => alimentos[id]));
        foreach (var (id, alternativa) in alternativas)
        {
            if (!guardada.Alternativas.TryGetValue(id, out var original))
                db.DietasAlternativasSnapshot.Add(alternativa);
            else if (!ReferenceEquals(original, alternativa))
                db.Entry(original).CurrentValues.SetValues(alternativa);
        }
        // Las alternativas eliminadas se borran por cascada junto con su referencia.
        db.DietasAlimentosSnapshot.RemoveRange(guardada.Alimentos.Values.Where(a => !alimentos.ContainsKey(a.AlimentoId)));
        dieta.VersionSnapshotNutricional = Version;
        if (!prepararActivacion) await db.SaveChangesAsync(token);
        return resultado;
    }

    private IQueryable<Dieta> ConsultarDieta(int profesional, int paciente, int dieta) =>
        db.Dietas.Where(d => d.Id == dieta && d.PacienteId == paciente && d.Paciente.NutricionistaId == profesional);

    private async Task<SnapshotNutricionalDieta> LeerFilasAsync(
        int dietaId, CancellationToken token, bool seguimiento = false)
    {
        var alimentos = db.DietasAlimentosSnapshot.Where(a => a.DietaId == dietaId);
        var alternativas = db.DietasAlternativasSnapshot.Where(a => a.DietaId == dietaId);
        return new(dietaId,
            await (seguimiento ? alimentos.AsTracking() : alimentos.AsNoTracking()).ToDictionaryAsync(a => a.AlimentoId, token),
            await (seguimiento ? alternativas.AsTracking() : alternativas.AsNoTracking()).ToDictionaryAsync(a => a.AlternativaItemComidaId, token));
    }

    private sealed record Principal(int Id, UnidadMedida Unidad);
    private sealed record Alternativa(int Id, int Origen, int Destino, int Grupo);
    private sealed record Referencias(Principal[] Principales, Alternativa[] Alternativas, HashSet<int> Alimentos);

    private async Task<Referencias> ReferenciasAsync(int dietaId, CancellationToken token)
    {
        var items = db.ItemsOpcionesComidas.Where(i =>
            i.OpcionSeccionComida.SeccionComida.Comida.DietaId == dietaId);
        var principales = await items.Select(i => new Principal(i.AlimentoId, i.UnidadMedida))
            .Distinct().ToArrayAsync(token);
        var alternativas = await items.SelectMany(i => i.Alternativas)
            .Select(a => new Alternativa(a.Id, a.ItemOpcionComida.AlimentoId, a.AlimentoId, a.GrupoEquivalenciaId))
            .ToArrayAsync(token);
        return new(principales, alternativas,
            principales.Select(i => i.Id).Concat(alternativas.Select(a => a.Destino)).ToHashSet());
    }

    private static void ValidarIntegridad(Dieta dieta, Referencias refs, SnapshotNutricionalDieta captura,
        bool primeraCaptura = false)
    {
        if ((!primeraCaptura && dieta.VersionSnapshotNutricional != Version)
            || (dieta.Estado == EstadoDieta.Activa && refs.Principales.Length == 0)
            || !refs.Alimentos.SetEquals(captura.Alimentos.Keys)
            || refs.Alternativas.Length != captura.Alternativas.Count
            || captura.Alimentos.Values.Any(a => a.VersionEsquema != Version || !Enum.IsDefined(a.OrigenCaptura)
                || a.CantidadBase <= 0 || !Enum.IsDefined(a.UnidadBase) || string.IsNullOrWhiteSpace(a.Nombre)
                || a.Calorias < 0 || a.Proteinas < 0 || a.Carbohidratos < 0 || a.Grasas < 0)
            || refs.Principales.Any(i => captura.Alimentos[i.Id].UnidadBase != i.Unidad)
            || refs.Alternativas.Any(r => !captura.Alternativas.TryGetValue(r.Id, out var a)
                || a.VersionEsquema != Version || !Enum.IsDefined(a.OrigenCaptura) || !Enum.IsDefined(a.Criterio)
                || string.IsNullOrWhiteSpace(a.NombreGrupo) || a.GrupoEquivalenciaId != r.Grupo
                || a.AlimentoOrigenId != r.Origen || a.AlimentoDestinoId != r.Destino))
            throw Incompleta();
    }

    private static SnapshotNutricionalInvalidoException Incompleta() => new();

    private static KeyNotFoundException NoEncontrada() => new("Dieta no encontrada.");
}
