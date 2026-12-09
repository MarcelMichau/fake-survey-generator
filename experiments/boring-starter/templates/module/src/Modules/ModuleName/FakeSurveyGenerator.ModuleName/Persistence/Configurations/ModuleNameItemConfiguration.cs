using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using FakeSurveyGenerator.ModuleName.Domain;

namespace FakeSurveyGenerator.ModuleName.Persistence.Configurations;

internal sealed class ModuleNameItemConfiguration : IEntityTypeConfiguration<ModuleNameItem>
{
    public void Configure(EntityTypeBuilder<ModuleNameItem> builder)
    {
        builder.ToTable("Items");
        builder.HasKey(item => item.Id);
        builder.Property(item => item.Id).HasConversion(id => id.Value, value => new ModuleNameItemId(value)).ValueGeneratedNever();
        builder.Property(item => item.Name).HasMaxLength(100);
        builder.HasIndex(item => item.Name).IsUnique();
    }
}
