using Microsoft.EntityFrameworkCore;
using NutriApp.Models.Alimentos;
using NutriApp.Models.Dietas;

namespace NutriApp.Data;

internal static class ConfiguracionSnapshotNutricional
{
    internal static void Configurar(ModelBuilder modelo)
    {
        modelo.Entity<Dieta>().ToTable(t => t.HasCheckConstraint(
            "CK_Dietas_VersionSnapshotNutricional", "\"VersionSnapshotNutricional\" > 0"));

        var alimento = modelo.Entity<DietaAlimentoSnapshot>();
        alimento.HasKey(a => new { a.DietaId, a.AlimentoId });
        alimento.HasOne<Dieta>().WithMany().HasForeignKey(a => a.DietaId).OnDelete(DeleteBehavior.Cascade);
        alimento.HasOne<Alimento>().WithMany().HasForeignKey(a => a.AlimentoId).OnDelete(DeleteBehavior.Restrict);
        alimento.Property(a => a.Nombre).HasMaxLength(150);
        alimento.Property(a => a.CantidadBase).HasPrecision(10, 2);
        alimento.Property(a => a.Calorias).HasPrecision(10, 2);
        alimento.Property(a => a.Proteinas).HasPrecision(10, 2);
        alimento.Property(a => a.Carbohidratos).HasPrecision(10, 2);
        alimento.Property(a => a.Grasas).HasPrecision(10, 2);
        alimento.ToTable(t =>
        {
            t.HasCheckConstraint("CK_DAS_Captura", "\"VersionEsquema\" > 0 AND \"OrigenCaptura\" IN (1,2)");
            t.HasCheckConstraint("CK_DAS_Base", "\"CantidadBase\" > 0 AND \"UnidadBase\" IN (1,2,3,4)");
            t.HasCheckConstraint("CK_DAS_Nutrientes",
                "\"Calorias\" >= 0 AND \"Proteinas\" >= 0 AND \"Carbohidratos\" >= 0 AND \"Grasas\" >= 0");
        });

        var alternativa = modelo.Entity<DietaAlternativaSnapshot>();
        alternativa.HasKey(a => a.AlternativaItemComidaId);
        alternativa.Property(a => a.AlternativaItemComidaId).ValueGeneratedNever();
        alternativa.HasOne<AlternativaItemComida>().WithOne()
            .HasForeignKey<DietaAlternativaSnapshot>(a => a.AlternativaItemComidaId).OnDelete(DeleteBehavior.Cascade);
        alternativa.HasOne<GrupoEquivalencia>().WithMany()
            .HasForeignKey(a => a.GrupoEquivalenciaId).OnDelete(DeleteBehavior.Restrict);
        alternativa.HasOne<DietaAlimentoSnapshot>().WithMany()
            .HasForeignKey(a => new { a.DietaId, a.AlimentoOrigenId }).OnDelete(DeleteBehavior.NoAction);
        alternativa.HasOne<DietaAlimentoSnapshot>().WithMany()
            .HasForeignKey(a => new { a.DietaId, a.AlimentoDestinoId }).OnDelete(DeleteBehavior.NoAction);
        alternativa.Property(a => a.NombreGrupo).HasMaxLength(150);
        alternativa.ToTable(t =>
        {
            t.HasCheckConstraint("CK_DAltS_Captura", "\"VersionEsquema\" > 0 AND \"OrigenCaptura\" IN (1,2)");
            t.HasCheckConstraint("CK_DAltS_Criterio", "\"Criterio\" IN (1,2,3,4)");
        });
    }
}
