using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Zinnur.Application.Common.Interfaces;
using Zinnur.Application.Jobs;
using Zinnur.Application.Notifications;
using Zinnur.Application.Notifications.Dtos;
using Zinnur.Application.Notifications.Services;
using Zinnur.Application.Scheduling.Services;
using Zinnur.Application.Settings;
using Zinnur.Application.Settings.Services;
using Zinnur.Application.Telegram;
using Zinnur.Domain.Enums;

namespace Zinnur.Application.LiveSessions.Services;

public interface ILessonReminderService
{
    /// <returns>Navbatga qo'yilgan (yangi) eslatmalar soni.</returns>
    Task<int> RunAsync(CancellationToken ct = default);
}

/// <summary>
/// ════════════════════════════════════════════════════════════════════
/// DARS ESLATMALARI — GURUH O'QUVCHILARIGA (2026-12-26)
/// ════════════════════════════════════════════════════════════════════
///
/// Ikki xabar:
///   • ERTALAB (09:00) — «bugun soat 14:00 da darsimiz bor»;
///   • DARSDAN 30 DAQIQA OLDIN.
///
/// ★ OLDINDAN REJALASHTIRILMAYDI (<c>SendAfter</c> ishlatilmaydi): qaror
///   yuborish LAHZASIDA jadvalning hozirgi holatidan olinadi. Shuning
///   uchun bekor qilingan yoki ko'chirilgan darsga eski vaqt bo'yicha
///   eslatma ketmaydi.
///
/// 🔴 FAQAT PLATFORMADA DARS O'TAYOTGAN GURUHLAR (standart holat). Jadval
///   hamma guruhga yasaladi, lekin ko'p guruh darsini hali bu yerda
///   boshlamaydi. Ularga «darsingiz bor» deyish o'quvchini ochilmaydigan
///   darsga chaqirardi. Belgi — oxirgi <see cref="ActiveGroupWindow"/>
///   ichida kamida bitta dars HAQIQATAN boshlangan. Paneldagi
///   <c>lessons.reminders_all_groups</c> bu shartni olib tashlaydi.
/// </summary>
public sealed class LessonReminderService(
    IApplicationDbContext db,
    ISettingsResolver settings,
    INotificationOutbox outbox,
    IScheduleTimeZoneProvider timeZone,
    TimeProvider clock) : ILessonReminderService
{
    /// <summary>Ertalabki xabar oynasi: [09:00, 10:00) mahalliy vaqtda.</summary>
    public const int MorningHour = 9;

    /// <summary>Darsdan necha daqiqa oldin eslatiladi.</summary>
    public const int SoonMinutes = 30;

    /// <summary>
    /// Server to'xtab turgan bo'lsa kechikkan eslatma shu chegaragacha
    /// ketadi; undan keyin baribir «Dars boshlandi» xabari keladi.
    /// </summary>
    public const int SoonMinimumMinutes = 10;

    /// <summary>
    /// Ertalab shundan yaqin darslar aytilmaydi — ularga 30 daqiqalik
    /// eslatma ketgan yoki hozir ketadi, ikkita xabar ustma-ust tushardi.
    /// </summary>
    public const int MorningMinimumLeadMinutes = 60;

    public static readonly TimeSpan ActiveGroupWindow = TimeSpan.FromDays(14);

    private sealed record Upcoming(long GroupId, string GroupName, DateTimeOffset Start);

    private sealed record Recipient(long StudentId, string FullName, long TelegramId, Upcoming Lesson);

    public async Task<int> RunAsync(CancellationToken ct = default)
    {
        var resolved = await settings.ResolveManyAsync(
            [
                Definition(SettingsRegistry.Keys.LessonRemindersEnabled),
                Definition(SettingsRegistry.Keys.LessonRemindersAllGroups),
            ],
            ct).ConfigureAwait(false);
        if (!IsOn(resolved[0].Value)) return 0;

        var allGroups = IsOn(resolved[1].Value);
        var now = clock.GetUtcNow();

        var queued = await RemindSoonAsync(now, allGroups, ct).ConfigureAwait(false)
            + await RemindMorningAsync(now, allGroups, ct).ConfigureAwait(false);

        if (queued > 0) await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return queued;
    }

    private async Task<int> RemindSoonAsync(DateTimeOffset now, bool allGroups, CancellationToken ct)
    {
        var lessons = await LoadLessonsAsync(
            now.AddMinutes(SoonMinimumMinutes), now.AddMinutes(SoonMinutes), now, allGroups, ct)
            .ConfigureAwait(false);

        var queued = 0;
        foreach (var r in await LoadRecipientsAsync(lessons, ct).ConfigureAwait(false))
        {
            var local = TimeZoneInfo.ConvertTime(r.Lesson.Start, timeZone.TimeZone);
            var minutesLeft = (int)Math.Ceiling((r.Lesson.Start - now).TotalMinutes);

            // ★ KALITDA DARS ID SI EMAS, VAQTI: jadval qayta yasalganda dars
            //   yangi ID oladi va o'quvchi ikkinchi xabar olardi. Vaqt
            //   ko'chsa kalit ham o'zgaradi — yangi vaqt eslatiladi.
            var stamp = r.Lesson.Start.UtcDateTime.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);
            if (await EnqueueAsync(
                    r, TelegramTemplates.LessonSoon,
                    TelegramTemplates.LessonSoonText(r.FullName, r.Lesson.GroupName, local, minutesLeft),
                    $"lesson_soon:{r.Lesson.GroupId}:{r.StudentId}:{stamp}", ct).ConfigureAwait(false))
            {
                queued++;
            }
        }

        return queued;
    }

    private async Task<int> RemindMorningAsync(DateTimeOffset now, bool allGroups, CancellationToken ct)
    {
        var local = TimeZoneInfo.ConvertTime(now, timeZone.TimeZone);
        if (local.Hour != MorningHour) return 0;

        var midnight = local.Date.AddDays(1);
        var dayEnd = new DateTimeOffset(midnight, timeZone.TimeZone.GetUtcOffset(midnight)).ToUniversalTime();

        var lessons = await LoadLessonsAsync(
            now.AddMinutes(MorningMinimumLeadMinutes), dayEnd.AddTicks(-1), now, allGroups, ct)
            .ConfigureAwait(false);

        var stamp = local.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var queued = 0;

        // Bir kunda ikki darsi bor o'quvchiga ham BITTA xabar.
        foreach (var own in (await LoadRecipientsAsync(lessons, ct).ConfigureAwait(false)).GroupBy(r => r.StudentId))
        {
            var first = own.First();
            var items = own
                .OrderBy(r => r.Lesson.Start)
                .Select(r => (r.Lesson.GroupName, TimeZoneInfo.ConvertTime(r.Lesson.Start, timeZone.TimeZone)))
                .ToList();

            if (await EnqueueAsync(
                    first, TelegramTemplates.LessonToday,
                    TelegramTemplates.LessonTodayText(first.FullName, items),
                    $"lesson_today:{first.StudentId}:{stamp}", ct).ConfigureAwait(false))
            {
                queued++;
            }
        }

        return queued;
    }

    private async Task<List<Upcoming>> LoadLessonsAsync(
        DateTimeOffset from, DateTimeOffset to, DateTimeOffset now, bool allGroups, CancellationToken ct)
    {
        var query = db.LiveSessions.AsNoTracking()
            .Where(s => s.Status == SessionStatus.Scheduled
                && s.ScheduledStart >= from && s.ScheduledStart <= to
                && s.Group!.IsActive
                && s.Group.Type != GroupType.Staff);

        if (!allGroups)
        {
            var since = now - ActiveGroupWindow;
            query = query.Where(s => db.LiveSessions.Any(h =>
                h.GroupId == s.GroupId && h.ActualStart != null && h.ActualStart >= since));
        }

        return await query
            .Select(s => new Upcoming(s.GroupId, s.Group!.Name, s.ScheduledStart))
            .ToListAsync(ct)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Qabul qiluvchilar qoidasi «Dars boshlandi» xabariniki bilan AYNAN bir
    /// xil (<c>LiveSessionService.EnqueueSessionStartedAsync</c>): faol a'zo,
    /// Telegram ulangan; kurator guruhida — bog'langan ustoz guruhlaridan.
    /// </summary>
    private async Task<List<Recipient>> LoadRecipientsAsync(List<Upcoming> lessons, CancellationToken ct)
    {
        var result = new List<Recipient>();

        foreach (var lesson in lessons)
        {
            var students = await db.GroupMembers.AsNoTracking()
                .Where(m => m.Status == MemberStatus.Active
                    && (m.GroupId == lesson.GroupId || m.Group!.CuratorGroupId == lesson.GroupId)
                    && m.Student!.IsActive
                    && m.Student.TelegramId != null)
                .Select(m => new { m.StudentId, m.Student!.FullName, TelegramId = m.Student.TelegramId!.Value })
                .Distinct()
                .ToListAsync(ct)
                .ConfigureAwait(false);

            result.AddRange(students.Select(s => new Recipient(s.StudentId, s.FullName, s.TelegramId, lesson)));
        }

        return result;
    }

    private async Task<bool> EnqueueAsync(
        Recipient recipient, string templateKey, string body, string key, CancellationToken ct) =>
        await outbox.EnqueueAsync(
            new NotificationRequest
            {
                Channel = NotificationChannel.Telegram,
                RecipientUserId = recipient.StudentId,
                RecipientAddress = recipient.TelegramId.ToString(CultureInfo.InvariantCulture),
                TemplateKey = templateKey,
                Body = body,
                IdempotencyKey = key,
            },
            ct).ConfigureAwait(false);

    private static bool IsOn(string? value) => SettingValueParser.TryReadBool(value, out var on) && on;

    private static SettingDefinition Definition(string key) =>
        SettingsRegistry.TryGet(key, out var definition)
            ? definition
            : throw new InvalidOperationException($"Sozlama registrda yo'q: {key}");
}

/// <summary>Dars eslatmalari — har daqiqada; vaqt oynalarini servis o'zi tekshiradi.</summary>
public sealed class LessonReminderJob(ILessonReminderService reminders) : IScheduledJob
{
    public string Name => "lesson-reminder";

    public TimeSpan Interval => TimeSpan.FromMinutes(1);

    public async Task<JobRunResult> RunAsync(CancellationToken ct = default)
    {
        var queued = await reminders.RunAsync(ct).ConfigureAwait(false);
        return queued == 0
            ? JobRunResult.Nothing
            : new JobRunResult(Processed: queued, Skipped: 0, Note: "dars eslatmasi");
    }
}
