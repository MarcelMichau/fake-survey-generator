using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using FakeSurveyGenerator.Surveys.Domain;

namespace FakeSurveyGenerator.Surveys.Persistence.Configurations;

internal sealed class SurveyConfiguration : IEntityTypeConfiguration<Survey>
{
    public const int MaximumTextLength = 250;

    public void Configure(EntityTypeBuilder<Survey> builder)
    {
        builder.ToTable("Surveys");
        builder.HasKey(survey => survey.Id);
        builder.Property(survey => survey.Id).UseHiLo("SurveyIds", SurveysDbContext.Schema);
        builder.Property(survey => survey.Topic).HasConversion<NonEmptyStringConverter>().HasMaxLength(MaximumTextLength);
        builder.Property(survey => survey.RespondentType).HasConversion<NonEmptyStringConverter>().HasMaxLength(MaximumTextLength);
        builder.Ignore(survey => survey.IsRigged);
        builder.HasOne<User>().WithMany().HasForeignKey(survey => survey.OwnerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(survey => new { survey.OwnerId, survey.CreatedOn });
        builder.OwnsMany(survey => survey.Options, option =>
        {
            option.ToTable("SurveyOptions");
            option.WithOwner().HasForeignKey("SurveyId");
            option.Property<int>("Id");
            option.HasKey("Id");
            option.Property(value => value.OptionText).HasConversion<NonEmptyStringConverter>().HasMaxLength(MaximumTextLength);
            option.Ignore(value => value.IsRigged);
        });
        builder.Navigation(survey => survey.Options).HasField("_options").UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
