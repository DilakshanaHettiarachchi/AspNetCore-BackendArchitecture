using Microsoft.EntityFrameworkCore;
using SharedDomain.Entities;

namespace DatabaseAccess.Persistence;

public partial class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public virtual DbSet<Application> Applications { get; set; }

    public virtual DbSet<Occupation> Occupations { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Application>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK_Person");

            entity.ToTable("Application", "mock");

            entity.HasIndex(e => e.OccupationId, "IX_Person_AppliedOccupationId");

            entity.HasIndex(e => e.Nic, "IX_Person_NIC");

            entity.HasIndex(e => e.NameWithInitials, "IX_Person_NameWithInitials");

            entity.HasIndex(e => e.Phone, "IX_Person_Phone");

            entity.HasIndex(e => e.Code, "UQ_Person_Code").IsUnique();

            entity.HasIndex(e => e.Nic, "UQ_Person_NIC").IsUnique();

            entity.Property(e => e.Id).HasMaxLength(128);
            entity.Property(e => e.Address).HasMaxLength(256);
            entity.Property(e => e.Code)
                .HasMaxLength(50)
                .IsUnicode(false);
            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysutcdatetime())");
            entity.Property(e => e.Dob).HasColumnName("DOB");
            entity.Property(e => e.Email).HasMaxLength(128);
            entity.Property(e => e.NameWithInitials).HasMaxLength(128);
            entity.Property(e => e.Nic)
                .HasMaxLength(20)
                .IsUnicode(false)
                .HasColumnName("NIC");
            entity.Property(e => e.Phone)
                .HasMaxLength(20)
                .IsUnicode(false);
            entity.Property(e => e.Rawversion)
                .IsRowVersion()
                .IsConcurrencyToken()
                .HasColumnName("RAWVERSION");

            entity.HasOne(d => d.Occupation).WithMany(p => p.Applications)
                .HasForeignKey(d => d.OccupationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Person_Occupation");
        });

        modelBuilder.Entity<Occupation>(entity =>
        {
            entity.ToTable("Occupation", "mock");

            entity.HasIndex(e => e.Code, "UQ_Occupation_Code").IsUnique();

            entity.Property(e => e.Code)
                .HasMaxLength(50)
                .IsUnicode(false);
            entity.Property(e => e.CreatedAt)
                .HasPrecision(0)
                .HasDefaultValueSql("(sysutcdatetime())");
            entity.Property(e => e.Enabled).HasDefaultValue(true);
            entity.Property(e => e.Name).HasMaxLength(128);
            entity.Property(e => e.Rawversion)
                .IsRowVersion()
                .IsConcurrencyToken()
                .HasColumnName("RAWVERSION");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
