using FSH.Modules.Authorization.Contracts;
using FSH.Modules.Authorization.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace FSH.Modules.Authorization.Data.Configurations;

public sealed class OrganizationalUnitConfiguration : IEntityTypeConfiguration<OrganizationalUnit>
{
    public void Configure(EntityTypeBuilder<OrganizationalUnit> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("OrganizationalUnits");
        builder.HasKey(x => x.Id);
        builder.HasAlternateKey(x => new { x.OrganizationId, x.Id });
        builder.Property(x => x.Id)
            .HasConversion(id => id.Value, value => new OrganizationalUnitId(value));
        builder.Property(x => x.OrganizationId)
            .HasConversion(id => id.Value, value => new OrganizationId(value))
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(x => x.ParentId)
            .HasConversion(
                id => id.HasValue ? id.Value.Value : (Guid?)null,
                value => value.HasValue ? new OrganizationalUnitId(value.Value) : (OrganizationalUnitId?)null);
        builder.Property(x => x.Name).HasMaxLength(256).IsRequired();
        builder.Property(x => x.Type).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.HasOne<OrganizationalUnit>()
            .WithMany()
            .HasForeignKey(x => new { x.OrganizationId, x.ParentId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.ParentId, x.Id }).HasDatabaseName("IX_OrganizationalUnits_Parent");
    }
}

public sealed class OrganizationalUnitMemberConfiguration : IEntityTypeConfiguration<OrganizationalUnitMember>
{
    public void Configure(EntityTypeBuilder<OrganizationalUnitMember> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.ToTable("OrganizationalUnitMembers");
        builder.HasKey(x => new { x.UnitId, x.UserId });
        builder.Property(x => x.UnitId)
            .HasConversion(id => id.Value, value => new OrganizationalUnitId(value));
        builder.Property(x => x.OrganizationId)
            .HasConversion(id => id.Value, value => new OrganizationId(value))
            .HasMaxLength(64)
            .IsRequired();
        builder.Property(x => x.UserId)
            .HasConversion(id => id.Value, value => new UserId(value))
            .HasMaxLength(128)
            .IsRequired();
        builder.Property(x => x.CreatedAt).IsRequired();
        builder.HasOne<OrganizationalUnit>()
            .WithMany()
            .HasForeignKey(x => new { x.OrganizationId, x.UnitId })
            .HasPrincipalKey(x => new { x.OrganizationId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => new { x.OrganizationId, x.UserId, x.UnitId })
            .HasDatabaseName("IX_OrganizationalUnitMembers_User");
    }
}
