using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zinnur.Domain.Entities;

namespace Zinnur.Infrastructure.Persistence.Configurations;

public sealed class AttendanceConfiguration : IEntityTypeConfiguration<Attendance>
{
    /// <summary>
    /// Qo'lda tuzatish sababi — bir jumla ("interneti uzildi", "kasal
    /// bo'lgani haqida ma'lumotnoma keltirdi"). Uzun matn uchun joy emas:
    /// sabab davomat jadvalidagi katakning ostida ko'rsatiladi.
    ///
    /// Audit jadvali AYNI chegarani ishlatadi — eski qiymat yangi
    /// qiymatga sig'masligi mumkin bo'lgan holat bo'lmasin.
    /// </summary>
    public const int ReasonMaxLength = 300;

    private static readonly JsonSerializerOptions SegmentJson = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<Attendance> builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.ToTable("Attendances");
        builder.HasKey(a => a.Id);

        builder.Property(a => a.Status).HasConversion<int>();

        builder.Property(a => a.Reason).HasMaxLength(ReasonMaxLength);

        // "Sababli" izohi (2026-08-16) — AYNI chegara, `Reason` bilan bir
        // xil mulohaza (izoh yuqorida).
        builder.Property(a => a.ExcuseReason).HasMaxLength(ReasonMaxLength);

        // Kirish-chiqish oraliqlari (2026-11-30) — jsonb. Eski qatorlarda `[]`.
        builder.Property(a => a.Segments)
            .HasColumnType("jsonb")
            .HasDefaultValueSql("'[]'::jsonb")
            .HasConversion(
                v => JsonSerializer.Serialize(v, SegmentJson),
                v => JsonSerializer.Deserialize<List<AttendanceSegment>>(v, SegmentJson) ?? new List<AttendanceSegment>(),
                new ValueComparer<List<AttendanceSegment>>(
                    (a, b) => (a ?? new List<AttendanceSegment>()).SequenceEqual(b ?? new List<AttendanceSegment>()),
                    v => v.Aggregate(0, (h, x) => HashCode.Combine(h, x.GetHashCode())),
                    v => v.ToList()));

        builder.HasOne(a => a.Session)
            .WithMany()
            .HasForeignKey(a => a.SessionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(a => a.Student)
            .WithMany()
            .HasForeignKey(a => a.StudentId)
            .OnDelete(DeleteBehavior.Restrict);

        // BITTA dars + BITTA o'quvchi = BITTA yozuv.
        // Zaif internetda o'quvchi 5-10 marta qayta ulanadi; `RegisterJoinAsync`
        // har safar "bormi?" deb qaraydi va yo'q bo'lsa yaratadi. Ikki parallel
        // ulanish bir vaqtda kelsa kod darajasidagi tekshiruv yetarli emas —
        // dublikat yozuvlar davomatni ikki barobar ko'rsatardi. Bu indeks
        // ikkinchi INSERT'ni bazada rad etadi.
        builder.HasIndex(a => new { a.SessionId, a.StudentId })
            .IsUnique()
            .HasDatabaseName("UX_Attendances_SessionId_StudentId");

        // "O'quvchining davomat tarixi" hisoboti uchun.
        builder.HasIndex(a => a.StudentId).HasDatabaseName("IX_Attendances_StudentId");
    }
}
