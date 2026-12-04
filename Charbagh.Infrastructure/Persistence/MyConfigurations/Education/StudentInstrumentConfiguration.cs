
using Charbagh.Domain.Entities.Education;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Charbagh.Infrastructure.Persistence.Configurations.Education;

public sealed class StudentInstrumentConfiguration
    : IEntityTypeConfiguration<StudentInstrument>
{
    public void Configure(EntityTypeBuilder<StudentInstrument> builder)
    {
        builder.Property(x => x.DefaultSessionFee)
            .HasPrecision(18, 2);
    }
}
