using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using FakeSurveyGenerator.Surveys.Domain;

namespace FakeSurveyGenerator.Surveys.Persistence.Configurations;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public const int MaximumTextLength = 250;
    public const int MaximumExternalUserIdLength = 200;

    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users");
        builder.HasKey(user => user.Id);
        builder.Property(user => user.Id).UseHiLo("UserIds", SurveysDbContext.Schema);
        builder.Property(user => user.DisplayName).HasConversion<NonEmptyStringConverter>().HasMaxLength(MaximumTextLength);
        builder.Property(user => user.EmailAddress).HasConversion<NonEmptyStringConverter>().HasMaxLength(MaximumTextLength);
        builder.Property(user => user.ExternalUserId).HasConversion<NonEmptyStringConverter>().HasMaxLength(MaximumExternalUserIdLength);
        builder.HasIndex(user => user.ExternalUserId).IsUnique();
    }
}
