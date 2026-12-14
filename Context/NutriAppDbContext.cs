using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using NutriApp.Enums;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Catalogo;
using NutriApp.Models.Competencias;
using NutriApp.Models.ControlSeguimiento;
using NutriApp.Models.Dietas;
using NutriApp.Models.Email;
using NutriApp.Models.InteligenciaArtificial;
using NutriApp.Models.Mensajes;
using NutriApp.Models.Notificaciones;
using NutriApp.Models.Pacientes;
using NutriApp.Models.Pagos;
using NutriApp.Models.PlantillasDietas;
using NutriApp.Models.Seguimiento;
using NutriApp.Models.Usuarios;

namespace NutriApp.Data;

public class NutriAppDbContext : IdentityDbContext<UsuarioAplicacion, IdentityRole<int>, int>
{
    public NutriAppDbContext(DbContextOptions<NutriAppDbContext> options)
        : base(options) { }

    // =========================
    // USUARIOS
    // =========================

    public DbSet<Nutricionista> Nutricionistas { get; set; }

    public DbSet<Paciente> Pacientes { get; set; }

    // =========================
    // PACIENTES
    // =========================

    public DbSet<PerfilPaciente> PerfilesPacientes { get; set; }

    public DbSet<NotaPaciente> NotasPacientes { get; set; }

    // =========================
    // ALIMENTOS
    // =========================

    public DbSet<CategoriaAlimento> CategoriasAlimentos { get; set; }

    public DbSet<Alimento> Alimentos { get; set; }

    public DbSet<GrupoEquivalencia> GruposEquivalencias { get; set; }

    public DbSet<EquivalenciaAlimento> EquivalenciasAlimentos { get; set; }

    // =========================
    // DIETAS
    // =========================

    public DbSet<Dieta> Dietas { get; set; }

    public DbSet<Comida> Comidas { get; set; }

    public DbSet<SeccionComida> SeccionesComidas { get; set; }

    public DbSet<OpcionSeccionComida> OpcionesSeccionesComidas { get; set; }

    public DbSet<ItemOpcionComida> ItemsOpcionesComidas { get; set; }

    public DbSet<AlternativaItemComida> AlternativasItemsComidas { get; set; }

    public DbSet<HidratacionDieta> HidratacionesDietas { get; set; }

    public DbSet<SuplementacionDieta> SuplementacionesDietas { get; set; }

    public DbSet<ItemSuplementacion> ItemsSuplementacion { get; set; }

    public DbSet<PagoPaciente> PagosPacientes { get; set; }

    // =========================
    // SEGUIMIENTO
    // =========================

    public DbSet<RegistroDiarioPaciente> RegistrosDiariosPacientes { get; set; }

    public DbSet<SeguimientoSemanalPaciente> SeguimientosSemanalesPacientes { get; set; }

    // =========================
    // NOTIFICACIONES
    // =========================

    public DbSet<Notificacion> Notificaciones { get; set; }

    // =========================
    // PLANTILLAS DE DIETA
    // =========================

    public DbSet<PlantillaDieta> PlantillasDietas { get; set; }

    // =========================
    // TURNOS
    // =========================
    public DbSet<Turno> Turnos { get; set; }

    public DbSet<Competencia> Competencias { get; set; }
    public DbSet<SolicitudCompetencia> SolicitudesCompetencias { get; set; }

    // =========================
    // CONTROL DE SEGUIMIENTO
    // =========================

    public DbSet<MensajePaciente> MensajesPacientes { get; set; }

    public DbSet<ControlSeguimientoPaciente> ControlesSeguimientoPacientes { get; set; }

    public DbSet<CatalogoInicializacion> CatalogosInicializados { get; set; }

    public DbSet<CuotaPaciente> CuotasPacientes { get; set; }

    public DbSet<RecordatorioCuota> RecordatoriosCuotas { get; set; }

    public DbSet<PlantillasDietaInicializacion>
    PlantillasDietasInicializadas
    { get; set; }

    // =========================
    // INTELIGENCIA ARTIFICIAL
    // =========================

    public DbSet<OperacionGeneracionIA> OperacionesGeneracionIA
    {
        get;
        set;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // MUY IMPORTANTE porque usamos Identity
        base.OnModelCreating(modelBuilder);

        ConfigurarUsuarios(modelBuilder);

        ConfigurarPacientes(modelBuilder);

        ConfigurarAlimentos(modelBuilder);

        ConfigurarDietas(modelBuilder);

        ConfigurarDecimales(modelBuilder);

        ConfigurarSeguimiento(modelBuilder);

        ConfigurarNotificaciones(modelBuilder);

        ConfigurarTurnos(modelBuilder);

        ConfigurarCompetencias(modelBuilder);

        ConfigurarPlantillasDietas(modelBuilder);

        ConfigurarControlSeguimiento(modelBuilder);

        ConfigurarMensajes(modelBuilder);

        ConfigurarCatalogoIniciacion(modelBuilder);
        ConfigurarSolicitudesCompetencias(modelBuilder);
        ConfigurarCuotasPacientes(modelBuilder);
        ConfigurarRecordatoriosCuotas(modelBuilder);
        ConfigurarConsumosEmailDiarios(modelBuilder);
        ConfigurarPlantillasDietaInicializacion(modelBuilder);

        ConfigurarOperacionesGeneracionIA(modelBuilder);
    }

    private static void ConfigurarSolicitudesCompetencias(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SolicitudCompetencia>(entity =>
        {
            // ======================================
            // PK
            // ======================================

            entity.HasKey(s => s.Id);

            // ======================================
            // PACIENTE
            // ======================================

            entity
                .HasOne(s => s.Paciente)
                .WithMany()
                .HasForeignKey(s => s.PacienteId)
                .OnDelete(DeleteBehavior.Restrict);

            // ======================================
            // COMPETENCIA GENERADA
            // ======================================

            entity
                .HasOne(s => s.Competencia)
                .WithMany()
                .HasForeignKey(s => s.CompetenciaId)
                .OnDelete(DeleteBehavior.Restrict);

            // ======================================
            // DATOS DE LA SOLICITUD
            // ======================================

            entity.Property(s => s.Nombre).IsRequired().HasMaxLength(150);

            entity.Property(s => s.Disciplina).IsRequired().HasMaxLength(100);

            entity.Property(s => s.FechaInicio).IsRequired();

            entity.Property(s => s.FechaFin).IsRequired(false);

            entity.Property(s => s.Lugar).HasMaxLength(200);

            entity.Property(s => s.ComentarioPaciente).HasMaxLength(1000);

            // ======================================
            // RESOLUCIÓN
            // ======================================

            entity.Property(s => s.Estado).IsRequired();

            entity.Property(s => s.MotivoRechazo).HasMaxLength(500);

            // ======================================
            // AUDITORÍA
            // ======================================

            entity.Property(s => s.FechaSolicitud).IsRequired();

            entity.Property(s => s.FechaResolucion).IsRequired(false);

            // ======================================
            // ÍNDICES
            // ======================================

            entity.HasIndex(s => new
            {
                s.PacienteId,
                s.Estado,
                s.FechaInicio,
            });

            entity.HasIndex(s => new { s.Estado, s.FechaSolicitud });

            entity.HasIndex(s => s.CompetenciaId).IsUnique();

            // ======================================
            // PREVENCIÓN DE SOLICITUDES DUPLICADAS
            // ======================================

            entity
                .Property<string>("NombreNormalizado")
                .HasComputedColumnSql("lower(btrim(\"Nombre\"))", stored: true)
                .IsRequired();

            entity
                .Property<string>("DisciplinaNormalizada")
                .HasComputedColumnSql("lower(btrim(\"Disciplina\"))", stored: true)
                .IsRequired();

            entity
                .HasIndex("PacienteId", "NombreNormalizado", "DisciplinaNormalizada", "FechaInicio")
                .IsUnique()
                .HasDatabaseName("UX_SolicitudesCompetencias_NoDuplicadas")
                .HasFilter("\"Estado\" IN (1, 2)");
        });
    }

    private void ConfigurarNotificaciones(ModelBuilder modelBuilder)
    {
        // ==========================================
        // NOTIFICACIONES
        // ==========================================

        modelBuilder.Entity<Notificacion>(entity =>
        {
            entity.HasKey(n => n.Id);

            // ======================================
            // USUARIO DESTINATARIO
            // ======================================

            entity
                .HasOne(n => n.Usuario)
                .WithMany()
                .HasForeignKey(n => n.UsuarioId)
                .OnDelete(DeleteBehavior.Cascade);

            // ======================================
            // NUTRICIONISTA EMISOR
            // ======================================

            entity
                .HasOne(n => n.EmisorNutricionista)
                .WithMany()
                .HasForeignKey(n => n.EmisorNutricionistaId)
                .OnDelete(DeleteBehavior.Restrict);

            // ======================================
            // CONTENIDO
            // ======================================

            entity.Property(n => n.Titulo).IsRequired().HasMaxLength(150);

            entity.Property(n => n.Mensaje).IsRequired().HasMaxLength(500);

            entity.Property(n => n.RecursoTipo).HasMaxLength(100);

            // ======================================
            // ENUM
            // ======================================

            entity.Property(n => n.Tipo).IsRequired();

            // ======================================
            // ESTADO
            // ======================================

            entity.Property(n => n.Leida).IsRequired().HasDefaultValue(false);

            entity.Property(n => n.FechaCreacion).IsRequired();

            // ======================================
            // ÍNDICES
            // ======================================

            entity.HasIndex(n => new { n.UsuarioId, n.FechaCreacion });

            entity.HasIndex(n => new { n.UsuarioId, n.Leida });

            entity.HasIndex(n => n.EmisorNutricionistaId);
        });
    }

    // ==========================================================
    // USUARIOS
    // ==========================================================

    private static void ConfigurarUsuarios(ModelBuilder modelBuilder)
    {
        modelBuilder
            .Entity<UsuarioAplicacion>()
            .HasDiscriminator<string>("TipoUsuario")
            .HasValue<UsuarioAplicacion>("Usuario")
            .HasValue<Nutricionista>("Nutricionista")
            .HasValue<Paciente>("Paciente");

        // Nutricionista 1 ---- N Pacientes

        modelBuilder
            .Entity<Paciente>()
            .HasOne(p => p.Nutricionista)
            .WithMany(n => n.Pacientes)
            .HasForeignKey(p => p.NutricionistaId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    // ==========================================================
    // PACIENTES
    // ==========================================================

    private static void ConfigurarPacientes(ModelBuilder modelBuilder)
    {
        // Paciente 1 ---- 1 PerfilPaciente

        modelBuilder
            .Entity<PerfilPaciente>()
            .HasOne(pp => pp.Paciente)
            .WithOne(p => p.Perfil)
            .HasForeignKey<PerfilPaciente>(pp => pp.PacienteId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<PerfilPaciente>().HasIndex(pp => pp.PacienteId).IsUnique();

        // Paciente 1 ---- N Notas

        modelBuilder
            .Entity<NotaPaciente>()
            .HasOne(n => n.Paciente)
            .WithMany(p => p.Notas)
            .HasForeignKey(n => n.PacienteId)
            .OnDelete(DeleteBehavior.Restrict);

        // Nutricionista 1 ---- N Notas

        modelBuilder
            .Entity<NotaPaciente>()
            .HasOne(n => n.Nutricionista)
            .WithMany(n => n.NotasPacientes)
            .HasForeignKey(n => n.NutricionistaId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder
            .Entity<PagoPaciente>()
            .HasOne(p => p.Paciente)
            .WithMany(p => p.Pagos)
            .HasForeignKey(p => p.PacienteId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder
            .Entity<PagoPaciente>()
            .HasIndex(p => new { p.PacienteId, p.ProximoVencimiento });
    }

    // ==========================================================
    // ALIMENTOS
    // ==========================================================

    private static void ConfigurarAlimentos(ModelBuilder modelBuilder)
    {
        // Nutricionista 1 ---- N Categorias

        modelBuilder
            .Entity<CategoriaAlimento>()
            .HasOne(c => c.Nutricionista)
            .WithMany(n => n.CategoriasAlimentos)
            .HasForeignKey(c => c.NutricionistaId)
            .OnDelete(DeleteBehavior.Restrict);

        // Categoria 1 ---- N Alimentos

        modelBuilder
            .Entity<Alimento>()
            .HasOne(a => a.Categoria)
            .WithMany(c => c.Alimentos)
            .HasForeignKey(a => a.CategoriaAlimentoId)
            .OnDelete(DeleteBehavior.Restrict);

        // Nutricionista 1 ---- N Alimentos

        modelBuilder
            .Entity<Alimento>()
            .HasOne(a => a.Nutricionista)
            .WithMany(n => n.Alimentos)
            .HasForeignKey(a => a.NutricionistaId)
            .OnDelete(DeleteBehavior.Restrict);

        // Nutricionista 1 ---- N GruposEquivalencia

        modelBuilder
            .Entity<GrupoEquivalencia>()
            .HasOne(g => g.Nutricionista)
            .WithMany(n => n.GruposEquivalencias)
            .HasForeignKey(g => g.NutricionistaId)
            .OnDelete(DeleteBehavior.Restrict);

        // GrupoEquivalencia 1 ---- N Equivalencias

        modelBuilder
            .Entity<EquivalenciaAlimento>()
            .HasOne(e => e.GrupoEquivalencia)
            .WithMany(g => g.Equivalencias)
            .HasForeignKey(e => e.GrupoEquivalenciaId)
            .OnDelete(DeleteBehavior.Cascade);

        // Alimento 1 ---- N Equivalencias

        modelBuilder
            .Entity<EquivalenciaAlimento>()
            .HasOne(e => e.Alimento)
            .WithMany(a => a.Equivalencias)
            .HasForeignKey(e => e.AlimentoId)
            .OnDelete(DeleteBehavior.Restrict);

        // El mismo alimento no puede estar repetido
        // dentro del mismo grupo de equivalencia.

        modelBuilder
            .Entity<EquivalenciaAlimento>()
            .HasIndex(e => new { e.GrupoEquivalenciaId, e.AlimentoId })
            .IsUnique();

        // Evita categorías repetidas para un nutricionista

        modelBuilder
            .Entity<CategoriaAlimento>()
            .HasIndex(c => new { c.NutricionistaId, c.Nombre })
            .IsUnique();

        // Evita alimentos repetidos para un nutricionista

        modelBuilder
            .Entity<Alimento>()
            .HasIndex(a => new { a.NutricionistaId, a.Nombre })
            .IsUnique();
    }

    // ==========================================================
    // DIETAS
    // ==========================================================

    private static void ConfigurarDietas(ModelBuilder modelBuilder)
    {
        // PACIENTE - DIETAS

        modelBuilder
            .Entity<Dieta>()
            .HasOne(d => d.Paciente)
            .WithMany(p => p.Dietas)
            .HasForeignKey(d => d.PacienteId)
            .OnDelete(DeleteBehavior.Restrict);

        // ÍNDICES DE INTEGRIDAD

        // Impide versiones duplicadas de un mismo paciente.
        modelBuilder
            .Entity<Dieta>()
            .HasIndex(d => new { d.PacienteId, d.Version })
            .IsUnique()
            .HasDatabaseName("UX_Dietas_Paciente_Version");

        // Permite solamente una dieta activa por paciente.
        modelBuilder
            .Entity<Dieta>()
            .HasIndex(d => d.PacienteId)
            .IsUnique()
            .HasDatabaseName("UX_Dietas_UnaActivaPorPaciente")
            .HasFilter($"\"Estado\" = {(int)EstadoDieta.Activa}");

        // DIETA - COMIDAS

        modelBuilder
            .Entity<Comida>()
            .HasOne(c => c.Dieta)
            .WithMany(d => d.Comidas)
            .HasForeignKey(c => c.DietaId)
            .OnDelete(DeleteBehavior.Cascade);

        // COMIDA - SECCIONES

        modelBuilder
            .Entity<SeccionComida>()
            .HasOne(s => s.Comida)
            .WithMany(c => c.Secciones)
            .HasForeignKey(s => s.ComidaId)
            .OnDelete(DeleteBehavior.Cascade);

        // SECCIÓN - OPCIONES

        modelBuilder
            .Entity<OpcionSeccionComida>()
            .HasOne(o => o.SeccionComida)
            .WithMany(s => s.Opciones)
            .HasForeignKey(o => o.SeccionComidaId)
            .OnDelete(DeleteBehavior.Cascade);

        // OPCIÓN - ÍTEMS

        modelBuilder
            .Entity<ItemOpcionComida>()
            .HasOne(i => i.OpcionSeccionComida)
            .WithMany(o => o.Items)
            .HasForeignKey(i => i.OpcionSeccionComidaId)
            .OnDelete(DeleteBehavior.Cascade);

        // ALIMENTO - ÍTEMS

        modelBuilder
            .Entity<ItemOpcionComida>()
            .HasOne(i => i.Alimento)
            .WithMany(a => a.ItemsComida)
            .HasForeignKey(i => i.AlimentoId)
            .OnDelete(DeleteBehavior.Restrict);

        // ÍTEM - ALTERNATIVAS

        modelBuilder
            .Entity<AlternativaItemComida>()
            .HasOne(a => a.ItemOpcionComida)
            .WithMany(i => i.Alternativas)
            .HasForeignKey(a => a.ItemOpcionComidaId)
            .OnDelete(DeleteBehavior.Cascade);

        // ALIMENTO - ALTERNATIVAS

        modelBuilder
            .Entity<AlternativaItemComida>()
            .HasOne(a => a.Alimento)
            .WithMany(a => a.Alternativas)
            .HasForeignKey(a => a.AlimentoId)
            .OnDelete(DeleteBehavior.Restrict);

        // GRUPO DE EQUIVALENCIA - ALTERNATIVAS

        modelBuilder
            .Entity<AlternativaItemComida>()
            .HasOne(a => a.GrupoEquivalencia)
            .WithMany()
            .HasForeignKey(a => a.GrupoEquivalenciaId)
            .OnDelete(DeleteBehavior.Restrict);

        // Evita alternativas repetidas para el mismo ítem.

        modelBuilder
            .Entity<AlternativaItemComida>()
            .HasIndex(a => new { a.ItemOpcionComidaId, a.AlimentoId })
            .IsUnique();

        // DIETA - HIDRATACIÓN

        modelBuilder
            .Entity<HidratacionDieta>()
            .HasOne(h => h.Dieta)
            .WithOne(d => d.Hidratacion)
            .HasForeignKey<HidratacionDieta>(h => h.DietaId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<HidratacionDieta>().HasIndex(h => h.DietaId).IsUnique();

        // DIETA - SUPLEMENTACIÓN

        modelBuilder
            .Entity<SuplementacionDieta>()
            .HasOne(s => s.Dieta)
            .WithOne(d => d.Suplementacion)
            .HasForeignKey<SuplementacionDieta>(s => s.DietaId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<SuplementacionDieta>().HasIndex(s => s.DietaId).IsUnique();

        // SUPLEMENTACIÓN - ÍTEMS

        modelBuilder
            .Entity<ItemSuplementacion>()
            .HasOne(i => i.SuplementacionDieta)
            .WithMany(s => s.Items)
            .HasForeignKey(i => i.SuplementacionDietaId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    // ==========================================================
    // PRECISION DECIMAL
    // ==========================================================

    private static void ConfigurarDecimales(ModelBuilder modelBuilder)
    {
        // PERFIL PACIENTE

        modelBuilder.Entity<PerfilPaciente>().Property(p => p.PesoInicial).HasPrecision(6, 2);

        modelBuilder.Entity<PerfilPaciente>().Property(p => p.Altura).HasPrecision(5, 2);

        // ALIMENTOS

        modelBuilder.Entity<Alimento>().Property(a => a.CantidadBase).HasPrecision(10, 2);

        modelBuilder.Entity<Alimento>().Property(a => a.Calorias).HasPrecision(10, 2);

        modelBuilder.Entity<Alimento>().Property(a => a.Proteinas).HasPrecision(10, 2);

        modelBuilder.Entity<Alimento>().Property(a => a.Carbohidratos).HasPrecision(10, 2);

        modelBuilder.Entity<Alimento>().Property(a => a.Grasas).HasPrecision(10, 2);

        // OBJETIVOS NUTRICIONALES DIARIOS - DIETA

        modelBuilder.Entity<Dieta>().Property(d => d.ObjetivoCalorias).HasPrecision(10, 2);

        modelBuilder.Entity<Dieta>().Property(d => d.ObjetivoProteinas).HasPrecision(10, 2);

        modelBuilder.Entity<Dieta>().Property(d => d.ObjetivoCarbohidratos).HasPrecision(10, 2);

        modelBuilder.Entity<Dieta>().Property(d => d.ObjetivoGrasas).HasPrecision(10, 2);

        // OBJETIVOS NUTRICIONALES POR COMIDA

        modelBuilder.Entity<Comida>().Property(c => c.ObjetivoCalorias).HasPrecision(10, 2);

        modelBuilder.Entity<Comida>().Property(c => c.ObjetivoProteinas).HasPrecision(10, 2);

        modelBuilder.Entity<Comida>().Property(c => c.ObjetivoCarbohidratos).HasPrecision(10, 2);

        modelBuilder.Entity<Comida>().Property(c => c.ObjetivoGrasas).HasPrecision(10, 2);

        // ITEMS DE DIETAS

        modelBuilder.Entity<ItemOpcionComida>().Property(i => i.Cantidad).HasPrecision(10, 2);

        modelBuilder.Entity<ItemSuplementacion>().Property(i => i.Cantidad).HasPrecision(10, 2);

        // PAGOS

        modelBuilder.Entity<PagoPaciente>().Property(p => p.Monto).HasPrecision(18, 2);

        // REGISTROS DIARIOS

        modelBuilder
            .Entity<RegistroDiarioPaciente>()
            .Property(r => r.CinturaCm)
            .HasPrecision(6, 2);

        modelBuilder.Entity<RegistroDiarioPaciente>().Property(r => r.CaderaCm).HasPrecision(6, 2);

        modelBuilder.Entity<RegistroDiarioPaciente>().Property(r => r.GemeloCm).HasPrecision(6, 2);

        modelBuilder.Entity<RegistroDiarioPaciente>().Property(r => r.CuelloCm).HasPrecision(6, 2);

        // SEGUIMIENTO SEMANAL

        modelBuilder
            .Entity<SeguimientoSemanalPaciente>()
            .Property(s => s.PesoActual)
            .HasPrecision(6, 2);
    }

    private static void ConfigurarSeguimiento(ModelBuilder modelBuilder)
    {
        // ==========================================
        // REGISTRO DIARIO
        // ==========================================

        modelBuilder
            .Entity<RegistroDiarioPaciente>()
            .HasOne(r => r.Paciente)
            .WithMany(p => p.RegistrosDiarios)
            .HasForeignKey(r => r.PacienteId)
            .OnDelete(DeleteBehavior.Restrict);

        /*
         * Un paciente solamente puede tener
         * un registro por fecha.
         */

        modelBuilder
            .Entity<RegistroDiarioPaciente>()
            .HasIndex(r => new { r.PacienteId, r.Fecha })
            .IsUnique();

        modelBuilder
            .Entity<RegistroDiarioPaciente>()
            .Property(r => r.Observaciones)
            .HasMaxLength(1000);

        // ==========================================
        // SEGUIMIENTO SEMANAL
        // ==========================================

        modelBuilder
            .Entity<SeguimientoSemanalPaciente>()
            .HasOne(s => s.Paciente)
            .WithMany(p => p.SeguimientosSemanales)
            .HasForeignKey(s => s.PacienteId)
            .OnDelete(DeleteBehavior.Restrict);

        /*
         * Un paciente solamente puede completar
         * un seguimiento para cada semana.
         *
         * FechaInicioSemana funciona como
         * identificador lógico de la semana.
         */

        modelBuilder
            .Entity<SeguimientoSemanalPaciente>()
            .HasIndex(s => new { s.PacienteId, s.FechaInicioSemana })
            .IsUnique();

        // ==========================================
        // LONGITUDES DE TEXTO
        // ==========================================

        modelBuilder
            .Entity<SeguimientoSemanalPaciente>()
            .Property(s => s.DetalleDigestiones)
            .HasMaxLength(1500);

        modelBuilder
            .Entity<SeguimientoSemanalPaciente>()
            .Property(s => s.DetalleMolestiaFisica)
            .HasMaxLength(1500);

        modelBuilder
            .Entity<SeguimientoSemanalPaciente>()
            .Property(s => s.RevisionNutricionista)
            .HasMaxLength(3000);
    }

    private static void ConfigurarTurnos(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Turno>(entity =>
        {
            // ======================================
            // PK
            // ======================================

            entity.HasKey(t => t.Id);

            // ======================================
            // PACIENTE
            // ======================================

            entity
                .HasOne(t => t.Paciente)
                .WithMany()
                .HasForeignKey(t => t.PacienteId)
                .OnDelete(DeleteBehavior.Restrict);

            // ======================================
            // FECHA
            // ======================================

            entity.Property(t => t.FechaHora).IsRequired();

            entity.Property(t => t.FechaCreacion).IsRequired();

            // ======================================
            // ENUMS
            // ======================================

            entity.Property(t => t.Modalidad).IsRequired();

            entity.Property(t => t.Estado).IsRequired();

            // ======================================
            // TEXTOS
            // ======================================

            entity.Property(t => t.Lugar).HasMaxLength(200);

            entity.Property(t => t.LinkReunion).HasMaxLength(500);

            entity.Property(t => t.Motivo).HasMaxLength(250);

            entity.Property(t => t.Observaciones).HasMaxLength(1000);

            // ======================================
            // ÍNDICES
            // ======================================

            /*
             * Consultaremos frecuentemente:
             *
             * turnos de un paciente
             * ordenados por fecha.
             */

            entity.HasIndex(t => new { t.PacienteId, t.FechaHora });

            /*
             * También consultaremos:
             *
             * próximos turnos programados.
             */

            entity.HasIndex(t => new { t.Estado, t.FechaHora });

            // Control de concurrencia mediante xmin de PostgreSQL.
            entity.Property(t => t.Version).IsRowVersion();
        });
    }

    // ==========================================================
    // PLANTILLAS DE DIETA
    // ==========================================================

    private static void ConfigurarCompetencias(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Competencia>(entity =>
        {
            // ======================================
            // PK
            // ======================================

            entity.HasKey(c => c.Id);

            // ======================================
            // PACIENTE
            // ======================================

            entity
                .HasOne(c => c.Paciente)
                .WithMany()
                .HasForeignKey(c => c.PacienteId)
                .OnDelete(DeleteBehavior.Restrict);

            // ======================================
            // INFORMACIÓN DE LA COMPETENCIA
            // ======================================

            entity.Property(c => c.Nombre).IsRequired().HasMaxLength(150);

            entity.Property(c => c.Disciplina).IsRequired().HasMaxLength(100);

            entity.Property(c => c.Lugar).HasMaxLength(200);

            entity.Property(c => c.Observaciones).HasMaxLength(1000);

            // ======================================
            // FECHAS
            // ======================================

            entity.Property(c => c.FechaInicio).IsRequired();

            entity.Property(c => c.FechaFin).IsRequired(false);

            // ======================================
            // ESTADO
            // ======================================

            entity.Property(c => c.Estado).IsRequired();

            // ======================================
            // AUDITORÍA
            // ======================================

            entity.Property(c => c.FechaCreacion).IsRequired();

            entity.Property(c => c.FechaActualizacion).IsRequired(false);

            // ======================================
            // CONTROL DE CONCURRENCIA
            // ======================================

            entity.Property(c => c.Version).IsRowVersion();

            // ======================================
            // ÍNDICES
            // ======================================

            entity.HasIndex(c => new { c.PacienteId, c.FechaInicio });

            entity.HasIndex(c => new { c.Estado, c.FechaInicio });
        });
    }

    private static void ConfigurarPlantillasDietas(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PlantillaDieta>(entity =>
        {
            entity.HasKey(p => p.Id);

            // ======================================
            // NUTRICIONISTA
            // ======================================

            entity
                .HasOne<Nutricionista>()
                .WithMany()
                .HasForeignKey(p => p.NutricionistaId)
                .OnDelete(DeleteBehavior.Restrict);

            // ======================================
            // DATOS
            // ======================================

            entity.Property(p => p.Nombre).IsRequired().HasMaxLength(150);

            entity.Property(p => p.Descripcion).HasMaxLength(500);

            /*
             * PostgreSQL guardará este string
             * como una columna JSONB real.
             */
            entity.Property(p => p.ContenidoJson).IsRequired().HasColumnType("jsonb");

            entity.Property(p => p.FechaCreacion).IsRequired();

            // ======================================
            // ÍNDICES
            // ======================================

            entity.HasIndex(p => p.NutricionistaId);

            entity.HasIndex(p => new { p.NutricionistaId, p.Nombre });
        });
    }


    private static void ConfigurarConsumosEmailDiarios(
    ModelBuilder modelBuilder
)
    {
        modelBuilder.Entity<ConsumoEmailDiario>(entity =>
        {
            entity.HasKey(c => c.FechaUtc);

            entity.Property(c => c.CantidadIntentos)
                .IsRequired();

            entity.Property(c => c.FechaActualizacionUtc)
                .IsRequired();

            entity.ToTable(
                "ConsumosEmailDiarios",
                tabla =>
                {
                    tabla.HasCheckConstraint(
                        "CK_ConsumosEmailDiarios_CantidadIntentos",
                        "\"CantidadIntentos\" >= 0"
                    );
                }
            );
        });
    }

    // ==========================================================
    // CONTROL DE SEGUIMIENTO
    // ==========================================================

    private static void ConfigurarControlSeguimiento(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ControlSeguimientoPaciente>(entity =>
        {
            entity.HasKey(c => c.Id);

            // ======================================
            // PACIENTE
            // ======================================

            entity
                .HasOne<Paciente>()
                .WithOne()
                .HasForeignKey<ControlSeguimientoPaciente>(c => c.PacienteId)
                .OnDelete(DeleteBehavior.Restrict);

            /*
             * Un paciente solamente puede tener
             * una configuración de seguimiento.
             */
            entity.HasIndex(c => c.PacienteId).IsUnique();

            // ======================================
            // CONFIGURACIÓN
            // ======================================

            entity.Property(c => c.Activo).IsRequired().HasDefaultValue(true);

            entity.Property(c => c.FrecuenciaDias).IsRequired();

            entity.Property(c => c.ProximoSeguimiento).IsRequired();

            entity.Property(c => c.FechaCreacion).IsRequired();

            // ======================================
            // CONSULTAS DE DASHBOARD
            // ======================================

            /*
             * Vamos a consultar muchísimo:
             *
             * WHERE Activo = true
             * ORDER BY ProximoSeguimiento
             */
            entity.HasIndex(c => new { c.Activo, c.ProximoSeguimiento });
        });
    }

    private static void ConfigurarMensajes(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MensajePaciente>(entity =>
        {
            entity.HasKey(m => m.Id);

            // ======================================
            // NUTRICIONISTA
            // ======================================

            entity
                .HasOne(m => m.Nutricionista)
                .WithMany()
                .HasForeignKey(m => m.NutricionistaId)
                .OnDelete(DeleteBehavior.Restrict);

            // ======================================
            // PACIENTE
            // ======================================

            entity
                .HasOne(m => m.Paciente)
                .WithMany()
                .HasForeignKey(m => m.PacienteId)
                .OnDelete(DeleteBehavior.Restrict);

            // ======================================
            // CONTENIDO
            // ======================================

            entity.Property(m => m.Titulo).IsRequired().HasMaxLength(150);

            entity.Property(m => m.Contenido).IsRequired().HasMaxLength(2000);

            // ======================================
            // FECHAS
            // ======================================

            entity.Property(m => m.FechaCreacion).IsRequired();

            // ======================================
            // ÍNDICES
            // ======================================

            entity.HasIndex(m => new { m.PacienteId, m.FechaCreacion });

            entity.HasIndex(m => new { m.NutricionistaId, m.PacienteId });
        });
    }

    private static void ConfigurarPlantillasDietaInicializacion(
    ModelBuilder modelBuilder
)
    {
        modelBuilder.Entity<PlantillasDietaInicializacion>(entity =>
        {
            entity.HasKey(p => p.Id);

            entity.HasIndex(p => p.NutricionistaId)
                .IsUnique();

            entity.Property(p => p.VersionPlantillas)
                .HasMaxLength(40)
                .IsRequired();

            entity.Property(p => p.FechaInicializacion)
                .IsRequired();

            entity
                .HasOne<Nutricionista>()
                .WithMany()
                .HasForeignKey(p => p.NutricionistaId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }


    private static void ConfigurarRecordatoriosCuotas(
    ModelBuilder modelBuilder
)
    {
        modelBuilder.Entity<RecordatorioCuota>(entity =>
        {
            entity.ToTable("RecordatoriosCuotas");

            entity.HasKey(r => new
            {
                r.CuotaPacienteId,
                r.FechaVencimiento
            });

            entity
                .HasOne(r => r.CuotaPaciente)
                .WithMany()
                .HasForeignKey(r => r.CuotaPacienteId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.Property(r => r.Estado)
                .IsRequired()
                .HasMaxLength(30);

            entity.Property(r => r.FechaReservaUtc)
                .IsRequired();

            entity.HasIndex(r => r.FechaReservaUtc);

            entity.ToTable(
                "RecordatoriosCuotas",
                tabla =>
                {
                    tabla.HasCheckConstraint(
                        "CK_RecordatoriosCuotas_Estado",
                        """
                    "Estado" IN (
                        'Reservado',
                        'Aceptado',
                        'Rechazado',
                        'Incierto',
                        'Omitido',
                        'NoConfigurado'
                    )
                    """
                    );
                }
            );
        });
    }



    private static void ConfigurarCuotasPacientes(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CuotaPaciente>(entity =>
        {
            entity.HasKey(c => c.Id);

            entity
                .HasOne(c => c.Paciente)
                .WithMany()
                .HasForeignKey(c => c.PacienteId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.Property(c => c.Concepto).IsRequired().HasMaxLength(150);

            entity.Property(c => c.Periodo).IsRequired();

            entity.Property(c => c.Monto).HasPrecision(18, 2).IsRequired();

            entity.Property(c => c.FechaVencimiento).IsRequired();

            entity.Property(c => c.Observaciones).HasMaxLength(1000);

            entity.Property(c => c.Anulada).HasDefaultValue(false);

            entity.Property(c => c.FechaCreacion).IsRequired();

            entity
                .HasIndex(c => new { c.PacienteId, c.Periodo })
                .IsUnique()
                .HasDatabaseName("UX_CuotasPacientes_Paciente_Periodo");

            entity.HasIndex(c => new { c.Anulada, c.FechaVencimiento });

            entity.HasAlternateKey(c => new { c.Id, c.PacienteId });

            entity.ToTable(
                "CuotasPacientes",
                tabla =>
                {
                    tabla.HasCheckConstraint("CK_CuotasPacientes_MontoPositivo", "\"Monto\" > 0");

                    tabla.HasCheckConstraint(
                        "CK_CuotasPacientes_Periodo",
                        "EXTRACT(DAY FROM \"Periodo\") = 1"
                    );
                }
            );
        });

        modelBuilder.Entity<PagoPaciente>(entity =>
        {
            entity
                .HasOne(p => p.CuotaPaciente)
                .WithMany(c => c.Pagos)
                .HasForeignKey(p => new
                {
                    p.CuotaPacienteId,
                    p.PacienteId
                })
                .HasPrincipalKey(c => new
                {
                    c.Id,
                    c.PacienteId
                })
                .OnDelete(DeleteBehavior.Restrict);

            // ==========================================
            // IDEMPOTENCIA DE PAGOS
            // ==========================================

            entity
                .HasIndex(p => new
                {
                    p.PacienteId,
                    p.ClaveIdempotencia
                })
                .IsUnique()
                .HasDatabaseName(
                    "UX_PagosPacientes_Paciente_ClaveIdempotencia"
                )
                .HasFilter("\"ClaveIdempotencia\" IS NOT NULL");
        });
    }

    private void ConfigurarCatalogoIniciacion(ModelBuilder modelBuilder)
    {
        // ==========================================
        // CATÁLOGO INICIAL
        // ==========================================

        modelBuilder.Entity<CatalogoInicializacion>(entidad =>
        {
            entidad.HasKey(x => x.Id);

            entidad.HasIndex(x => x.NutricionistaId).IsUnique();

            entidad.Property(x => x.VersionCatalogo).HasMaxLength(40).IsRequired();

            entidad
                .HasOne<Nutricionista>()
                .WithMany()
                .HasForeignKey(x => x.NutricionistaId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigurarOperacionesGeneracionIA(
    ModelBuilder modelBuilder
)
    {
        modelBuilder.Entity<OperacionGeneracionIA>(
            entidad =>
            {
                entidad.ToTable("OperacionesGeneracionIA");

                entidad.HasKey(x => x.Id);

                entidad.Property(x => x.Id)
                    .ValueGeneratedNever();

                entidad.Property(x => x.HashSolicitud)
                    .HasMaxLength(64)
                    .IsRequired();

                entidad.Property(x => x.Estado)
                    .HasConversion<int>()
                    .IsRequired();

                entidad.Property(x => x.FechaCreacionUtc)
                    .IsRequired();

                entidad.Property(x => x.BloqueoHastaUtc)
                    .IsRequired();

                // Impide utilizar dos veces una misma
                // clave dentro del mismo nutricionista.

                entidad.HasIndex(x => new
                {
                    x.NutricionistaId,

                    x.ClaveIdempotencia
                })
                    .IsUnique()
                    .HasDatabaseName(
                        "UX_OperacionesIA_Nutricionista_Clave"
                    );

                // Consultas de consumo individual.

                entidad.HasIndex(x => new
                {
                    x.NutricionistaId,

                    x.FechaCreacionUtc
                })
                    .HasDatabaseName(
                        "IX_OperacionesIA_Nutricionista_Fecha"
                    );

                // Consultas de consumo global.

                entidad.HasIndex(x => x.FechaCreacionUtc)
                    .HasDatabaseName(
                        "IX_OperacionesIA_Fecha"
                    );

                // Consultas de operaciones en curso.

                entidad.HasIndex(x => new
                {
                    x.NutricionistaId,

                    x.Estado,

                    x.BloqueoHastaUtc
                })
                    .HasDatabaseName(
                        "IX_OperacionesIA_Bloqueos"
                    );

                entidad.Property(x => x.HashPropuesta)
                    .HasMaxLength(64);

                entidad.Property(x => x.HashCatalogo)
                    .HasMaxLength(64);

                entidad.HasIndex(x => x.DietaConfirmadaId)
                    .IsUnique()
                    .HasFilter("\"DietaConfirmadaId\" IS NOT NULL")
                    .HasDatabaseName(
                        "UX_OperacionesIA_DietaConfirmada"
                    );
            }
        );
    }
}
