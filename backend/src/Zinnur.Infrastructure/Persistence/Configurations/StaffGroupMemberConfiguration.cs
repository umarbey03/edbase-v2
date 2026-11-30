using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zinnur.Domain.Entities;

namespace Zinnur.Infrastructure.Persistence.Configurations;

public sealed class StaffGroupMemberConfiguration : IEntityTypeConfiguration<StaffGroupMember>
{
    public void Configure(EntityTypeBuilder<StaffGroupMember> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("StaffGroupMembers");
        builder.HasKey(m => m.Id);

        builder.HasOne(m => m.Group)
            .WithMany(g => g.StaffMembers)
            .HasForeignKey(m => m.GroupId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(m => m.User)
            .WithMany()
            .HasForeignKey(m => m.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(m => new { m.GroupId, m.UserId })
            .IsUnique()
            .HasDatabaseName("UX_StaffGroupMembers_GroupId_UserId");

        builder.HasIndex(m => m.UserId).HasDatabaseName("IX_StaffGroupMembers_UserId");
    }
}
