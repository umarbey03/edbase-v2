using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Zinnur.Application.Common;
using Zinnur.Application.Common.Exceptions;
using Zinnur.Application.Common.Interfaces;
using Zinnur.Application.Common.Models;
using Zinnur.Application.LiveSessions.Dtos;
using Zinnur.Application.Notifications;
using Zinnur.Application.Notifications.Dtos;
using Zinnur.Application.Notifications.Services;
using Zinnur.Application.Payments.Services;
using Zinnur.Application.Penalties.Services;
using Zinnur.Application.Recordings.Services;
using Zinnur.Application.Scheduling.Services;
using Zinnur.Application.Settings;
using Zinnur.Application.Settings.Services;
using Zinnur.Application.Telegram;
using Zinnur.Domain.Common;
using Zinnur.Domain.Entities;
using Zinnur.Domain.Enums;

namespace Zinnur.Application.LiveSessions.Services;

/// <summary>
/// Jonli dars use-case'lari. Ruxsat tekshiruvining YAGONA joyi —
/// controller ham, SignalR hub ham shu servisga tayanadi (DRY).
/// </summary>
public sealed class LiveSessionService(
    IApplicationDbContext db,
    ILiveKitTokenService liveKit,
    ILiveKitRoomControl roomControl,
    ILiveSessionNotifier notifier,
    IPaymentBlockService paymentBlock,
    ILessonAccrualService accrual,
    IScheduleTimeZoneProvider timeZone,
    IScheduleService schedule,
    IAutoRecordingScheduler autoRecording,
    INotificationOutbox outbox,
    IPresenceService presence,
    IPenaltyService penalties,
    ICacheService cache,
    ISettingsResolver settings,
    ILogger<LiveSessionService> logger,
    TimeProvider clock) : ILiveSessionService
{
    /// <summary>
    /// Kalendar so'rovining eng uzun oralig'i (kun).
    ///
    /// NIMA UCHUN CHEGARA BOR: <c>?from=2000-01-01&amp;to=2100-01-01</c>
    /// butun bazani bitta javobga yig'ishga urinardi. Uch oy — kalendar
    /// ko'rinishi uchun yetarlidan ham ko'p (odatda bir oy so'raladi).
    /// </summary>
    private const int MaxCalendarDays = 92;

    public async Task<IReadOnlyList<LiveSessionDto>> ListForUserAsync(
        long userId, CancellationToken ct = default)
    {
        var user = await LoadUserAsync(userId, ct);
        var now = clock.GetUtcNow();

        // Kelajakdagi va hozir jonli bo'lgan darslar
        var query = db.LiveSessions
            .AsNoTracking()
            .Include(s => s.Group)
            .Where(s => s.Status != SessionStatus.Cancelled && s.ScheduledEnd >= now.AddHours(-6));

        query = ScopeByRole(query, user);

        var rows = await query
            .OrderBy(s => s.ScheduledStart)
            .Take(100)
            .ToListAsync(ct);

        var hostNames = await ResolveHostNamesAsync(rows, ct);

        // "Guruhda nechta o'quvchi bor" va "hozir nechta kishi xonada"
        // (2026-08-18, loyiha egasi talabi). Ikkalasi ham PAKETDA olinadi
        // — qator boshiga so'rov yuborilmaydi.
        var studentCounts = await CountStudentsAsync(rows, ct);
        var onlineCounts = await CountOnlineAsync(rows, ct);

        return rows
            .Select(s => Map(
                s,
                IsHost(s, user),
                HostUserId(s) is { } hostId ? hostNames.GetValueOrDefault(hostId) : null,
                studentCounts.GetValueOrDefault(s.GroupId),
                onlineCounts.TryGetValue(s.Id, out var online) ? online : null))
            .ToList();
    }

    /// <summary>
    /// Shu darsni olib boradigan xodimning User Id'si.
    ///
    /// ★ AVVAL <see cref="LiveSession.HostId"/>, SO'NG guruh o'rindig'i
    /// (2026-08-18 da to'g'rilandi). Ilgari bu yerda FAQAT o'rindiq
    /// o'qilardi, sababi esa shunday yozilgan edi: *"`HostId` darsni
    /// HAQIQATDA boshlagan kishini bildiradi va u `Scheduled` darsda hali
    /// `null`"*. Bu faraz ENDI NOTO'G'RI:
    ///   • dars jadval tuzilishidayoq host bilan tug'iladi
    ///     (<c>ScheduleGenerator</c> -> <c>planned.ToEntity(groupId, group.HostId)</c>);
    ///   • ustoz almashsa <c>ScheduleService.RetargetHostAsync</c> uni
    ///     kelgusi darslarda qayta yozadi;
    ///   • o'rinbosar tayinlanganda AYNAN shu maydon almashadi
    ///     (<see cref="LiveSession.AssignSubstitute"/>) va oylik ham
    ///     shunga qarab hisoblanadi (<c>LessonAccrualService</c>).
    ///
    /// 🔴 NIMA UCHUN MUHIM: o'rinbosarli darsda "Jonli darslar" paneli va
    /// o'quvchi kalendari ASL ustozning ismini ko'rsatardi, "Ustozlar
    /// holati" paneli esa o'rinbosarni — bitta dars haqida ikki xil javob.
    ///
    /// O'rindiq FALLBACK bo'lib qoladi: <c>HostId</c> bo'sh bo'lsa
    /// (guruhga xodim biriktirilmagan yoki katalogdan oldingi eski yozuv),
    /// avvalgidek <c>Type</c>ga qarab ustoz yoki kurator o'qiladi.
    /// </summary>
    private static long? HostUserId(LiveSession s) =>
        s.HostId ?? (s.Type == SessionType.Assistant ? s.Group?.AssistantId : s.Group?.TeacherId);

    /// <summary>
    /// Ro'yxat uchun ismlarni BITTA qo'shimcha so'rovda oladi — har qator
    /// uchun alohida so'rov N+1 bo'lardi (100 tagacha dars bir sahifada).
    /// </summary>
    private async Task<IReadOnlyDictionary<long, string>> ResolveHostNamesAsync(
        IReadOnlyList<LiveSession> sessions, CancellationToken ct)
    {
        var ids = sessions.Select(HostUserId).Where(id => id is not null).Select(id => id!.Value).Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<long, string>();

        return await db.Users
            .AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName })
            .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<CalendarSessionDto>> GetCalendarAsync(
        long userId, DateOnly fromDate, DateOnly toDate, CancellationToken ct = default)
    {
        var user = await LoadUserAsync(userId, ct);

        if (fromDate > toDate)
            throw Invalid("fromDate", "Boshlanish sanasi tugash sanasidan keyin bo'lishi mumkin emas.");

        if (toDate.DayNumber - fromDate.DayNumber + 1 > MaxCalendarDays)
            throw Invalid("toDate", $"Oraliq {MaxCalendarDays} kundan oshmasin.");

        var zone = timeZone.TimeZone;

        // Mahalliy kun chegaralari -> UTC. `to` KIRADI, shuning uchun
        // keyingi kunning boshi olinadi: kun oxirini `23:59:59` deb yozish
        // o'sha oxirgi soniyadagi darsni yo'qotardi.
        var fromUtc = LocalWallClock.StartOfDayUtc(fromDate, zone);
        var toUtc = LocalWallClock.StartOfDayUtc(toDate.AddDays(1), zone);

        // ★ Bekor qilingani ham QAYTADI (izoh interfeysda).
        var query = db.LiveSessions.AsNoTracking()
            .Where(s => s.ScheduledStart >= fromUtc && s.ScheduledStart < toUtc);

        query = ScopeByRole(query, user);

        // ★ N+1 YO'Q: davomat ichki (korrelyatsion) so'rov bilan AYNI
        // `SELECT` da keladi. Har dars uchun alohida so'rov yuborilsa
        // bir oylik kalendar 20+ borish-kelish bo'lardi.
        var rows = await query
            .OrderBy(s => s.ScheduledStart)
            .ThenBy(s => s.Id)
            .Select(s => new CalendarRow(
                s.Id,
                s.GroupId,
                s.Group!.Name,
                s.Title,
                s.Type,
                s.Status,
                s.HostId,
                s.Group.TeacherId,
                s.Group.AssistantId,
                db.Attendances
                    .Where(a => a.SessionId == s.Id && a.StudentId == userId)
                    .Select(a => (AttendanceStatus?)a.Status)
                    .FirstOrDefault(),
                s.ScheduledStart,
                s.ScheduledEnd))
            .ToListAsync(ct);

        // ★ USTOZ ISMI (2026-09-09, loyiha egasi: "dars yozuvlari qismida
        //   har bir yozuvda ustoz nomi ham ko'rinib turishi kerak").
        //   Yozuvlar ro'yxati AYNAN shu kalendardan quriladi
        //   (`RecordingService.ListAsync`), shuning uchun ism shu yerda.
        //   BITTA qo'shimcha so'rov — `ResolveHostNamesAsync` bilan AYNI
        //   mulohaza (N+1 emas). Qoida `HostUserId` bilan bir xil:
        //   o'rinbosar > (kurator darsi ? kurator : ustoz).
        var hostIds = rows
            .Select(EffectiveHostId)
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .Distinct()
            .ToList();

        var hostNames = hostIds.Count == 0
            ? new Dictionary<long, string>()
            : await db.Users.AsNoTracking()
                .Where(u => hostIds.Contains(u.Id))
                .Select(u => new { u.Id, u.FullName })
                .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        return rows.ConvertAll(row => new CalendarSessionDto(
            row.Id,
            row.GroupId,
            row.GroupName,
            row.Title,
            row.Type.ToString(),
            row.Status.ToString(),
            LocalWallClock.LocalDate(row.ScheduledStart, zone),
            row.ScheduledStart,
            row.ScheduledEnd,
            IsHost(user, row.HostId, row.Type, row.TeacherId, row.AssistantId),
            row.MyAttendance?.ToString(),
            EffectiveHostId(row) is { } hostId && hostNames.TryGetValue(hostId, out var hostName)
                ? hostName
                : null));

        // `HostUserId(LiveSession)` ning proyeksiya uchun nusxasi — entity yo'q.
        static long? EffectiveHostId(CalendarRow row) =>
            row.HostId ?? (row.Type == SessionType.Assistant ? row.AssistantId : row.TeacherId);
    }

    /// <inheritdoc />
    public async Task<PagedResult<SessionStatsDto>> GetStatsAsync(
        SessionStatsQuery query, long userId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var user = await LoadUserAsync(userId, ct);

        // 🔴 O'QUVCHI CHETLATILADI. Controller atributi ham shuni aytadi,
        // lekin qoida SHU YERDA ham bor: hub yoki kelajakdagi boshqa
        // chaqiruvchi atributdan o'tmaydi va sanoqlar guruhdagi BOSHQA
        // o'quvchilar haqida ma'lumot beradi.
        if (user.Role == UserRole.Student)
            throw new ForbiddenException("Darslar jadvali faqat xodimlar uchun.");

        var page = Math.Max(query.Page, 1);
        var pageSize = Math.Clamp(query.PageSize, 1, MaxStatsPageSize);

        var rows = db.LiveSessions.AsNoTracking();

        // ★ RUXSAT QAYTA IXTIRO QILINMAYDI — `ScopeByRole` ro'yxat va
        //   kalendar bilan AYNI qoida. Uchinchi nusxa yozilsa, ulardan biri
        //   vaqt o'tib zaifroq qolib ketardi (izoh `ScopeByRole` da).
        rows = ScopeByRole(rows, user);

        if (query.Status is { } status)
            rows = rows.Where(s => s.Status == status);

        if (query.GroupId is { } groupId)
            rows = rows.Where(s => s.GroupId == groupId);

        var total = await rows.CountAsync(ct);

        // ★ TARTIB — YANGIDAN ESKIGA. Jadval "qanday o'tdi" savoliga javob
        //   beradi, ya'ni eng qiziq qator — oxirgi dars. O'sish tartibida
        //   ustoz 8 oy oldingi darsdan boshlab varaqlashi kerak bo'lardi.
        //   `Id` — teng vaqtli darslarda tartib so'rovdan so'rovga sakramasin.
        var items = await rows
            .OrderByDescending(s => s.ScheduledStart)
            .ThenByDescending(s => s.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(s => new StatsRow(
                s.Id,
                s.GroupId,
                s.Group!.Name,
                s.Title,
                s.Type,
                s.Status,
                s.HostId,
                s.Group.TeacherId,
                s.Group.AssistantId,
                s.ScheduledStart,
                s.ScheduledEnd,
                s.ActualStart,
                s.ActualEnd,

                // ★ N+1 YO'Q: ikkala sanoq ham AYNI `SELECT` ichidagi
                //   korrelyatsion so'rov. Har dars uchun alohida so'rov
                //   yuborilsa, 20 qatorlik sahifa 40 ta borish-kelish
                //   bo'lardi — aynan `attendance-matrix.ts` qochgan narsa.
                //
                // A'ZOLAR SANOG'I `GroupService.Project` bilan AYNI ifoda:
                // kurator guruhida a'zolar bevosita yo'q, ular bog'langan
                // ustoz guruhlaridan keladi. Ikki shart bitta ifodada —
                // oddiy guruhda ikkinchisi hech qachon rost bo'lmaydi.
                db.GroupMembers.Count(m => m.Status == MemberStatus.Active
                    && (m.GroupId == s.GroupId
                        || (s.Group.Type == GroupType.Curator
                            && m.Group!.CuratorGroupId == s.GroupId))),

                // QATNASHGANLAR: `Present` + `Late` + `Partial`. Sabab va
                // yozuvi yo'q o'quvchi holati — `SessionStatsDto` izohida.
                db.Attendances.Count(a => a.SessionId == s.Id
                    && (a.Status == AttendanceStatus.Present
                     || a.Status == AttendanceStatus.Late
                     || a.Status == AttendanceStatus.Partial)),

                // R30: DARS TAHLILI BORMI va xulosasi qanday.
                //
                // ★ AYNI `SELECT` ichida, `UX_SessionReviews_SessionId`
                //   indeksi bo'yicha — yuqoridagi ikki sanoq bilan AYNI
                //   naqsh va AYNI sabab (N+1 dan qochish).
                //
                // ⚠️ Bu yerda RUXSAT tekshirilmaydi va kerak ham emas:
                //    so'rovning O'ZI `ScopeByRole` bilan cheklangan, ya'ni
                //    ustoz faqat o'z guruhlarining darslarini ko'radi, va
                //    o'quvchi bu metodga UMUMAN kira olmaydi (yuqorida 403).
                db.SessionReviews
                    .Where(r => r.SessionId == s.Id)
                    .Select(r => (SessionReviewVerdict?)r.Verdict)
                    .FirstOrDefault()))
            .ToListAsync(ct);

        var mapped = items.ConvertAll(row => new SessionStatsDto(
            row.Id,
            row.GroupId,
            row.GroupName,
            row.Title,
            row.Type.ToString(),
            row.Status.ToString(),
            row.ScheduledStart,
            row.ScheduledEnd,
            row.ActualStart,
            row.ActualEnd,

            // Davomiylik SQL'da emas, XOTIRADA: qoida Domain'da
            // (`LiveSession.PlannedMinutesOf` / `ActualMinutesOf`) va u
            // yerda bitta nusxada turadi. `DateTimeOffset` ayirmasini
            // Postgres'ga o'girishga tayanmaymiz — `GroupService` da
            // `AddMonths` bilan AYNI mulohaza.
            LiveSession.PlannedMinutesOf(row.ScheduledStart, row.ScheduledEnd),
            LiveSession.ActualMinutesOf(row.ActualStart, row.ActualEnd),
            row.StudentCount,
            row.AttendedCount,
            IsHost(user, row.HostId, row.Type, row.TeacherId, row.AssistantId),
            row.ReviewVerdict is not null,
            row.ReviewVerdict?.ToString()));

        return new PagedResult<SessionStatsDto>(mapped, page, pageSize, total);
    }

    public async Task<LiveSessionDto> GetAsync(long sessionId, long userId, CancellationToken ct = default)
    {
        var (session, user) = await LoadAndAuthorizeAsync(sessionId, userId, ct);
        return Map(session, IsHost(session, user), await ResolveHostNameAsync(session, ct));
    }

    public async Task<LiveSessionDto> StartAsync(long sessionId, long userId, CancellationToken ct = default)
    {
        var (session, user) = await LoadAndAuthorizeAsync(sessionId, userId, ct, tracking: true);

        HealStaleHost(session, user);

        if (!CanManage(session, user))
            throw new ForbiddenException("Faqat dars hosti darsni boshlay oladi.");

        session.Start(clock.GetUtcNow());       // biznes qoidalari Domain'da

        // ═══════════════════════════════════════════════════════════════
        // AVTOMATIK YOZUV — TRIGGER AYNAN SHU YERDA (2026-08-13)
        //
        // ★ NIMA UCHUN SHU NUQTA, BOSHQASI EMAS. Bu — darsning `Live`
        //   holatiga o'tadigan YAGONA joyi, ya'ni "yozuv boshlanishi
        //   kerak" degan qaror bir marta va bir joyda tug'iladi. Muqobil
        //   nuqtalar ATAYLAB rad etildi:
        //     • `room_started` webhook'i — u LiveKit'dan keladi, ya'ni
        //       bizning holat mashinamizdan MUSTAQIL; xona ustoz "Darsni
        //       boshlash" ni bosmasdan ham ochilishi mumkin (birinchi
        //       kirgan odam ochadi) va yozuv rejalashtirilgan darsdan
        //       oldin ketardi;
        //     • watchdog'ning o'zi guruhlarni skanerlashi — bu eski
        //       tizimning naqshi va u AYNAN shu uch nuqtani bir-biridan
        //       bexabar qilib qo'ygan edi (izoh: `RecordingWatchdogJob`).
        //
        // 🔴 EGRESS BU YERDA KUTILMAYDI. Metod faqat navbatga qator
        //    qo'shadi va tashqi xizmatga UMUMAN bormaydi — sabab va
        //    narxi `IAutoRecordingScheduler` izohida. Ya'ni yozuvning
        //    nosozligi darsni boshlashni SEKINLASHTIRA OLMAYDI, chunki
        //    boshlash yo'lida yozuv xizmati umuman ishtirok etmaydi.
        //
        // ★ AYNI TRANZAKSIYA: qator quyidagi `SaveChanges` bilan darsning
        //   `Live` holati bilan BIRGA yoziladi. Alohida saqlash bo'lsa
        //   "dars jonli, lekin navbat qatori yo'q" (yoki teskarisi)
        //   holati yuzaga kelardi.
        // ═══════════════════════════════════════════════════════════════
        await autoRecording.EnqueueAsync(session, ct);

        // ═══════════════════════════════════════════════════════════════
        // TELEGRAM XABARI O'QUVCHILARGA (2026-08-18)
        //
        // ★ NIMA UCHUN SHU YERDA: darsning `Live` ga o'tadigan YAGONA
        //   nuqtasi shu (yuqoridagi izoh) — xabar ham AYNAN shu qarordan
        //   tug'ilishi kerak.
        //
        // ★ NAVBATGA YOZILADI, YUBORILMAYDI: `INotificationOutbox`
        //   shartnomasi — qatorlar quyidagi `SaveChanges` bilan darsning
        //   `Live` holati bilan BITTA tranzaksiyada saqlanadi. Telegram'ga
        //   `OutboxWorker` keyin boradi. Aks holda "xabar ketdi, lekin
        //   dars boshlanmadi" holati yuzaga kelardi (eski tizimning xatosi,
        //   `MessageOutbox` izohida batafsil).
        //
        // 🔴 XABAR YUBORISH DARSNI BOSHLASHNI TO'XTATA OLMAYDI: bu yerda
        //    tashqi xizmatga UMUMAN borilmaydi — faqat qator qo'shiladi.
        // ═══════════════════════════════════════════════════════════════
        await EnqueueSessionStartedAsync(session, ct);

        // ★ KECHIKISH JARIMASI (2026-08-18) — AYNI nuqtada, chunki
        //   "necha daqiqa kech boshlandi" aynan shu yerda aniq. Jarima
        //   `Pending` bo'lib tug'iladi va oylikka TEGMAYDI: uni
        //   administrator ko'rib chiqadi (sabab `PenaltyStatus` izohida).
        //   `SaveChanges` quyida — darsning `Live` holati bilan BITTA
        //   tranzaksiyada.
        // Ustozlar darsi o'quv jarayoni intizomiga kirmaydi — jarima yo'q.
        if (session.Group is not { IsStaffGroup: true })
            await penalties.DetectLateStartAsync(session, ct);

        // ═══════════════════════════════════════════════════════════════
        // 🔴 BIR VAQTDA KELGAN IKKI "BOSHLASH" SO'ROVI (2026-09-05)
        //
        // ★ NIMA UCHUN BU YERDA PAYDO BO'LDI: yozuv navbatining
        //   idempotentlik tekshiruvi (`IAutoRecordingScheduler`) —
        //   `SELECT`, qator yozilishi esa quyidagi `SaveChanges` da. Ikki
        //   so'rov bir vaqtda kelsa IKKALASI ham "qator yo'q" deb xulosa
        //   qiladi. Ilgari natija JIMGINA ikkinchi qator bo'lardi; endi
        //   baza uni unikal indeks bilan to'sadi
        //   (`UX_SessionRecordings_SessionId_Pipeline_Active`) va
        //   yutqazgan tranzaksiya yiqiladi.
        //
        // ★ TRANZAKSIYANING TO'LIQ ORQAGA QAYTISHI — TO'G'RI NATIJA,
        //   "yo'qotish" emas. Dars ALLAQACHON jonli (yutgan so'rov uni
        //   yozib bo'lgan), yutqazgan so'rovning qolgan yozuvlari esa
        //   TAKROR bo'lardi: o'quvchilarga ikkinchi "dars boshlandi"
        //   xabari va ikkinchi kechikish jarimasi. Ya'ni indeks bu yerda
        //   yozuv qatorini emas, BUTUN takroriy amalni to'sib turibdi.
        //
        // ⚠️ FAQAT YOZUV QATORI TO'QNAShUVI TUTILADI (`Entries` da
        //    qo'shilayotgan `SessionRecording` bor). Boshqa har qanday
        //    `DbUpdateException` — bizning xatomiz va u 500 bo'lib
        //    ko'rinishi KERAK; uni ham 409 qilib yashirish nosozlikni
        //    "foydalanuvchi noto'g'ri bosdi" ga aylantirardi.
        // ═══════════════════════════════════════════════════════════════
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (HasAddedRecording(ex))
        {
            // ⚠️ `Entries` YIQILGAN TO'PLAMNING HAMMASINI beradi, ya'ni
            //    "ichida yozuv qatori bor" degani hali "aynan u yiqildi"
            //    degani emas. Shuning uchun xulosa BAZADAN tasdiqlanadi:
            //    raqib qator HAQIQATAN paydo bo'lganmi. Bo'lmasa — bu
            //    boshqa nosozlik va u YASHIRILMAYDI.
            var lostTheRace = await db.SessionRecordings
                .AsNoTracking()
                .AnyAsync(
                    r => r.SessionId == session.Id
                      && r.Status != RecordingStatus.Completed
                      && r.Status != RecordingStatus.Failed,
                    ct);

            if (!lostTheRace)
                throw;

            throw new ConflictException(
                "Bu dars boshqa so'rov bilan bir vaqtda boshlandi. Sahifani yangilang.");
        }

        await RegisterWaitingStudentsAsync(session, ct);

        // COMMIT-THEN-SEND (`EndAsync` dagi AYNI qoida): xonada kutayotgan
        // o'quvchilar video ulanishini O'ZI boshlaydi — sahifani yangilashi
        // yoki "Qayta urinish" ni bosishi shart emas.
        await notifier.SessionStartedAsync(session.Id, ct);

        return Map(session, isHost: true, await ResolveHostNameAsync(session, ct));
    }

    /// <summary>
    /// Yiqilgan saqlash AYNAN takroriy yozuv qatoridanmi.
    ///
    /// ★ NIMA UCHUN INDEKS NOMI BO'YICHA EMAS: nom Infrastructure
    /// qatlamida (EF konfiguratsiyasi) va uni bu yerda satr sifatida
    /// takrorlash ikkita bir-birini bilmaydigan nusxa yasardi. Bundan
    /// tashqari matn Postgres drayveridan keladi va u versiyaga bog'liq.
    /// `Entries` esa EF ning O'Z ma'lumoti: yiqilgan to'plamda yangi
    /// yozuv qatori bo'lganini u aniq aytadi.
    /// </summary>
    private static bool HasAddedRecording(DbUpdateException exception) =>
        exception.Entries.Any(entry =>
            entry.Entity is SessionRecording && entry.State == EntityState.Added);

    public async Task<LiveSessionDto> EndAsync(long sessionId, long userId, CancellationToken ct = default)
    {
        var (session, user) = await LoadAndAuthorizeAsync(sessionId, userId, ct, tracking: true);

        if (!CanManage(session, user))
            throw new ForbiddenException("Faqat dars hosti darsni yakunlay oladi.");

        var now = clock.GetUtcNow();
        session.End(now);

        // Ochiq davomat seanslarini yopamiz va yakuniy holatni qo'yamiz
        var attendances = await db.Attendances
            .AsTracking()
            .Where(a => a.SessionId == sessionId)
            .ToListAsync(ct);

        foreach (var a in attendances)
            a.Finalize(now);

        await db.SaveChangesAsync(ct);

        // ═══════════════════════════════════════════════════════════════
        // BOSQICHMA-BOSQICH HISOBLASH (2026-08-16) — AYNAN SHU NUQTA.
        //
        // ★ NEGA ALOHIDA SAQLOV, YUQORIDAGI BILAN BIRGA EMAS: dars
        // yakunlash (ustoz uchun) va davomat yakunlash pul bilan bog'liq
        // MUAMMO tufayli HECH QACHON muvaffaqiyatsiz bo'lmasligi kerak —
        // ular allaqachon YUQORIDA, o'z holicha saqlangan. Hisoblash esa
        // `Payment` jadvalining `xmin` optimistik qulfi tufayli nazariy
        // poyga holatida yiqilishi mumkin (`LessonAccrualService` izohi);
        // bu METOD o'zi xatoni ICHKARIDA tutadi va hech qachon bu yerga
        // otib chiqmaydi — shuning uchun keyingi qatorlarga try/catch
        // shart emas.
        //
        // ★ HAR IKKI CHAQIRUV NUQTASINI QAMRAB OLADI: bu — `session.End()`
        // ning Application qatlamidagi YAGONA chaqiruv joyi (grep bilan
        // tasdiqlangan). `SessionAutoCloseJob` ham `EndAsync` orqali
        // o'tadi, ya'ni ustoz "Yakunlash" tugmasini bossa ham, avto-
        // yakunlash fon vazifasi forsé yopsa ham — ikkalasida ham AYNAN
        // shu bitta yo'ldan hisoblanadi.
        // ═══════════════════════════════════════════════════════════════
        await accrual.AccrueForSessionAsync(sessionId, userId, ct);

        // ★ COMMIT-THEN-SEND: xabar faqat ma'lumot YOZILGANDAN keyin ketadi.
        // Teskarisi bo'lsa (avval xabar, keyin saqlash) saqlash yiqilganda
        // o'quvchilarda "dars tugadi" ekrani chiqib, baza esa darsni jonli deb
        // turaverardi — eski tizimning xatosi aynan shu edi.
        //
        // Yuborish O'ZI hech qachon istisno ko'tarmaydi (port kelishuvi),
        // shuning uchun bu yerda try/catch YO'Q: xato ikki joyda yutilsa
        // sababini topib bo'lmay qolardi.
        await notifier.SessionEndedAsync(sessionId, ct);

        // Presence ro'yxati darhol tozalanadi — aks holda u 8 soatlik TTL
        // tugaguncha "xonada N kishi" deb ko'rinib turardi. Xato darsni
        // yakunlashni buzmaydi: TTL baribir tozalaydi.
        try
        {
            await presence.ClearAsync(sessionId, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LiveSessionLog.PresenceClearFailed(logger, ex, sessionId);
        }

        // ★ XONANI YOPISH (2026-10-31) — xabar va presence'dan KEYIN: o'quvchi
        //   avval "dars tugadi" ekranini oladi, keyin media uziladi. Teskari
        //   tartibda u bir lahza "ulanish uzildi, qayta ulanmoqda" ko'rardi.
        await CloseRoomsAsync(session, ct);

        return Map(session, isHost: true, await ResolveHostNameAsync(session, ct));
    }

    /// <summary>
    /// ════════════════════════════════════════════════════════════════════
    /// TASODIFAN YAKUNLANGAN DARSNI QAYTA OCHISH (2026-12-01)
    /// ════════════════════════════════════════════════════════════════════
    ///
    /// Holat: host telefonda "Yakunlash" ni xato bosdi, tinglovchilar esa
    /// darsni "yakunlangan" deb ko'rib kira olmadi. Endi host 5 daqiqa
    /// ichida darsni qaytaradi.
    ///
    /// ★ PULGA TEGILMAYDI: yakunlashda yozilgan to'lov/oylik qatorlari
    ///   joyida qoladi; dars qayta yakunlanganda `AccrueForSessionAsync`
    ///   muvofiqlashtiradi va farq bo'lmagani uchun hech narsa o'zgarmaydi.
    /// ★ DAVOMAT: yakuniy holat qayta yakunlashda qayta hisoblanadi —
    ///   qayta kirganlarning oraliqlari davom etadi.
    /// ★ YOZUV: avvalgi yozuv yopilgan bo'lishi mumkin, shuning uchun
    ///   navbatga qayta qo'yiladi (faol yozuv bo'lsa — no-op).
    /// ★ XABAR: "dars boshlandi" Telegram'ga QAYTA ketadi — chiqib ketgan
    ///   tinglovchi dars davom etayotganini aynan shundan biladi.
    /// </summary>
    public async Task<LiveSessionDto> ReopenAsync(long sessionId, long userId, CancellationToken ct = default)
    {
        var (session, user) = await LoadAndAuthorizeAsync(sessionId, userId, ct, tracking: true);

        if (!CanManage(session, user))
            throw new ForbiddenException("Faqat dars hosti darsni qayta ocha oladi.");

        session.Reopen(clock.GetUtcNow());

        await autoRecording.EnqueueAsync(session, ct);
        await EnqueueSessionStartedAsync(session, ct);
        await db.SaveChangesAsync(ct);

        await notifier.SessionStartedAsync(session.Id, ct);

        return Map(session, isHost: true, await ResolveHostNameAsync(session, ct));
    }

    /// <summary>
    /// ════════════════════════════════════════════════════════════════════
    /// DARS TUGAGACH LIVEKIT XONASINI YOPISH (2026-10-31)
    /// ════════════════════════════════════════════════════════════════════
    ///
    /// 🔴 MUAMMO (livekit-review 3-risk, DEPLOY_UBUNTU Ilova A 4-risk):
    /// dars yakunlansa ham xona ochiq qolardi va token yana 30 daqiqa amal
    /// qilardi — o'quvchilar dars tugagach NAZORATSIZ xonada qolishi mumkin
    /// edi (yozuvsiz, kuzatuvsiz). Endi asosiy xona VA ichki guruh xonalari
    /// (<c>{xona}-b{n}</c>) darhol yopiladi.
    ///
    /// ★ HECH QACHON YIQILMAYDI: dars bazada allaqachon yakunlangan, pul
    ///   hisoblangan. LiveKit javob bermasa xona baribir oxirgi odam
    ///   chiqqach 5 daqiqada o'zi yopiladi (<c>empty_timeout</c>) — ya'ni
    ///   nosozlik faqat logda.
    ///
    /// ★ ICHKI GURUHLAR HOLATI REDIS'DAN (<c>BreakoutService.StateKey</c>):
    ///   ochiq guruhlar soni faqat u yerda ma'lum.
    /// </summary>
    private async Task CloseRoomsAsync(LiveSession session, CancellationToken ct)
    {
        try
        {
            if (!await CloseRoomOnEndAsync(ct)) return;

            var stateKey = BreakoutService.StateKey(session.Id);
            var breakouts = await cache.GetAsync<BreakoutState>(stateKey, ct);

            if (breakouts is not null)
            {
                foreach (var room in breakouts.Rooms)
                {
                    await DeleteRoomAsync(
                        BreakoutService.RoomName(session.RoomName, room.Number), session.Id, ct);
                }

                await cache.RemoveAsync(stateKey, ct);
            }

            await DeleteRoomAsync(session.RoomName, session.Id, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LiveSessionLog.RoomCloseFailed(logger, ex, session.Id, session.RoomName);
        }
    }

    private async Task DeleteRoomAsync(string roomName, long sessionId, CancellationToken ct)
    {
        var result = await roomControl.DeleteRoomAsync(roomName, ct);

        if (!result.Succeeded)
            LiveSessionLog.RoomCloseRejected(logger, sessionId, roomName, result.Error ?? "?");
    }

    /// <summary>Panel kaliti <c>livekit.close_room_on_end</c>; o'qib bo'lmasa — YOQIQ (xavfsiz tomon).</summary>
    private async Task<bool> CloseRoomOnEndAsync(CancellationToken ct)
    {
        if (!SettingsRegistry.TryGet(SettingsRegistry.Keys.LiveKitCloseRoomOnEnd, out var definition))
            return true;

        var resolved = await settings.ResolveAsync(definition, ct);

        return !SettingValueParser.TryReadBool(resolved.Value, out var enabled) || enabled;
    }

    /// <summary>
    /// Darsni qo'lda bekor qiladi (masalan ustoz kasal bo'lib qolsa).
    /// Bayram bilan AYNI mexanizm ishlatadi — bekor qilingandan keyin
    /// guruh jadvali qayta tuziladi va oxiriga BITTA qo'shimcha (o'rnini
    /// bosuvchi) dars avtomatik qo'shiladi (`ScheduleGenerator.Build`
    /// izohi).
    ///
    /// ⚠️ FAQAT ACADEMIC/ADMIN (loyiha egasi: *"buni qo'lda o'quv va admin
    /// bo'limi orqali qilinishi kerak bo'ladi"*) — ustoz/kurator o'z
    /// darsini o'zi bekor qila olmaydi, faqat host sifatida boshlay/yakunlay
    /// oladi (`IsHost` tekshiruvi yuqoridagi metodlarda).
    /// </summary>
    public async Task<LiveSessionDto> CancelAsync(
        long sessionId, string? reason, long userId, CancellationToken ct = default)
    {
        var (session, user) = await LoadAndAuthorizeAsync(sessionId, userId, ct, tracking: true);

        if (user.Role is not (UserRole.Admin or UserRole.Academic))
            throw new ForbiddenException("Darsni faqat o'quv bo'limi yoki admin bekor qila oladi.");

        var now = clock.GetUtcNow();
        session.Cancel(reason, now);

        await schedule.RegenerateAsync(session.Group!, ct);
        await db.SaveChangesAsync(ct);

        return Map(session, isHost: true, await ResolveHostNameAsync(session, ct));
    }

    /// <summary>
    /// Darsni "bepul" deb belgilaydi. ⚠️ FAQAT ACADEMIC/ADMIN — `CancelAsync`
    /// bilan AYNI mulohaza (moliyaviy oqibat, ustoz/kurator o'zi qaror
    /// qilolmaydi).
    ///
    /// ★ DARS ALLAQACHON YAKUNLANGAN bo'lsa (va pul allaqachon yechilgan
    /// bo'lsa) ham ISHLAYDI: bayroq qo'yilgandan KEYIN `accrual.
    /// AccrueForSessionAsync` chaqiriladi — u `session.Status == Ended`
    /// bo'lsa AVVAL hisoblangan summalarni HAQIQATDA orqaga qaytaradi
    /// (`LessonAccrualService` sinf izohi). Hali yakunlanmagan darsda bu
    /// chaqiruv ichkarida hech narsa qilmaydi — `EndAsync` o'zi keyinroq
    /// yangi bayroqni ko'rib hisoblaydi.
    /// </summary>
    public async Task<FreeLessonStatusDto> SetFreeLessonAsync(
        long sessionId, SetFreeLessonRequest request, long userId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var (session, user) = await LoadAndAuthorizeAsync(sessionId, userId, ct, tracking: true);

        if (user.Role is not (UserRole.Admin or UserRole.Academic))
            throw new ForbiddenException("Darsni faqat o'quv bo'limi yoki administrator bepul qila oladi.");

        var now = clock.GetUtcNow();
        session.SetFreeLesson(request.IsFree, request.PayrollExcluded, request.Reason, now);

        await db.SaveChangesAsync(ct);

        await accrual.AccrueForSessionAsync(sessionId, userId, ct);

        return new FreeLessonStatusDto(
            session.Id, session.IsFreeLesson, session.FreeLessonReason, session.PayrollExcluded);
    }

    public async Task<LiveKitJoinDto> CreateJoinTokenAsync(
        long sessionId, long userId, CancellationToken ct = default)
    {
        var (session, user) = await LoadAndAuthorizeAsync(sessionId, userId, ct);
        var host = IsHost(session, user);
        var observer = IsObserver(session, user);

        // ★ YAKUNLANGAN DARSGA HECH KIM KIRMAYDI — HOST HAM (2026-12-01).
        //   Ilgari host yakunlangan xonaga qayta kira olardi va "dars
        //   ketyapti" deb bo'sh xonada kutib qolardi, tinglovchilar esa
        //   darsni yakunlangan deb ko'rardi. Xato yakunlangan bo'lsa —
        //   host uni `ReopenAsync` bilan qayta ochadi.
        if (session.Status is SessionStatus.Ended or SessionStatus.Cancelled)
            throw new ConflictException("Dars yakunlangan.");

        // O'quvchi faqat dars BOSHLANGANDAN keyin kira oladi
        if (!host && !observer)
        {
            if (session.Status == SessionStatus.Scheduled)
                throw new ConflictException("Dars hali boshlanmagan — ustoz boshlaganda kira olasiz.");
        }

        // ★ QARZDORLIK DARVOZASI (FAZA 4.3) — AYNAN SHU YERDA.
        //
        // Token JONLI XONAGA KIRISH kaliti: u berilgandan keyin serverning
        // "yo'q" deyishi mumkin emas, chunki klient to'g'ridan-to'g'ri
        // LiveKit'ga ulanadi. Ya'ni tekshiruv token BERILISHIDAN oldin
        // bo'lishi shart — ro'yxat yoki sahifa darajasida emas.
        //
        // Faqat O'QUVCHIGA: ustoz va kurator o'z darsiga hech qachon
        // bloklanmaydi. Qarzsiz o'quvchi uchun bu bitta indeksli
        // `SUM` so'rovi (`IX_Payments_StudentId_Status`).
        // ★ USTOZ CHIQARGAN O'QUVCHI (2026-10-31) — shu dars davomida qayta
        //   token olmaydi. Belgi Redis'da, dars uzunligidan uzoq yashaydi.
        if (!host && user.Role == UserRole.Student
            && await LiveRoomRemoval.IsRemovedAsync(cache, sessionId, user.Id, ct))
        {
            throw new ForbiddenException(LiveRoomRemoval.RemovedMessage);
        }

        if (!host && user.Role == UserRole.Student)
            await paymentBlock.EnsureAllowedAsync(user.Id, PaymentBlockScope.Live, ct);

        var token = liveKit.CreateAccessToken(new LiveKitTokenRequest(
            RoomName: session.RoomName,
            Identity: user.Id.ToString(CultureInfo.InvariantCulture),
            DisplayName: user.FullName,
            // Kuzatuvchi efirga chiqmaydi — faqat ko'radi va eshitadi.
            CanPublish: !observer,
            IsHost: host,
            Ttl: JoinTokenTtl(session, clock.GetUtcNow()),
            // Admin va o'quv bo'limi kuzatuvchi bo'lsa — ustoz va o'quvchilarga
            // ko'rinmaydi (2026-10-23, loyiha egasi qarori). Kurator va asl
            // ustoz kuzatuvchi bo'lsa ham ko'rinib turadi.
            Hidden: observer && user.Role is UserRole.Admin or UserRole.Academic or UserRole.Methodist));

        return new LiveKitJoinDto(liveKit.ServerUrl, token, session.RoomName, host, session.EndsAt);
    }

    // ---------------------------------------------------------------- token muddati

    /// <summary>Token dars tugagach qancha yashaydi.</summary>
    /// <remarks>
    /// Ulanish uzilib qayta tiklanishi, sahifa yangilanishi va soatlar
    /// farqi uchun zaxira. `DEPLOY_UBUNTU.md` Ilova A, 4-risk tavsiyasi:
    /// "dars davomiyligi + 30 daqiqa".
    /// </remarks>
    private static readonly TimeSpan JoinTokenGrace = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Eng qisqa muddat — dars tugashiga oz qolganda ham token ISHLASHI kerak.
    /// Usiz "darsning oxirgi daqiqasida ulana olmadim" holati paydo bo'lardi.
    /// </summary>
    private static readonly TimeSpan MinJoinTokenTtl = TimeSpan.FromMinutes(15);

    /// <summary>Yuqori chegara — buzuq jadval qiymati tokenni cheksiz qilib qo'ymasin.</summary>
    private static readonly TimeSpan MaxJoinTokenTtl = TimeSpan.FromHours(6);

    /// <summary>
    /// ════════════════════════════════════════════════════════════════════
    /// 🔴 TOKEN MUDDATI DARSGA BOG'LANADI (2026-08-22)
    /// ════════════════════════════════════════════════════════════════════
    ///
    /// Ilgari har token 6 SOAT yashardi (<c>LiveKitTokenService.DefaultTtl</c>)
    /// va hech bir chaqiruvchi buni o'zgartirmasdi. Oqibati
    /// (`DEPLOY_UBUNTU.md` Ilova A, 4-risk):
    ///
    ///   guruhdan CHIQARILGAN yoki QARZI uchun bloklangan o'quvchi allaqachon
    ///   olingan tokeni bilan xonaga 6 soat davomida QAYTA KIRA OLARDI.
    ///
    /// Bu darvozaning O'ZI teshik emas edi — yuqoridagi tekshiruvlar YANGI
    /// token berishni to'g'ri rad etadi. Lekin klient LiveKit'ga
    /// TO'G'RIDAN-TO'G'RI ulanadi (shu metod izohida yozilgan sabab), ya'ni
    /// eski token bizning API'ni umuman chetlab o'tardi.
    ///
    /// ★ ENDI: token darsning tugash vaqtidan 30 daqiqa keyin o'ladi.
    ///   Jonli darsda <c>EndsAt</c> uzaytirishlarni ham hisobga oladi
    ///   (<c>ExtendedMin</c>), ya'ni ustoz darsni uzaytirsa token ham
    ///   birga uzayadi — lekin faqat KEYINGI so'rovda, chunki muddat token
    ///   berilayotgan paytda hisoblanadi. Bu yetarli: uzaytirish darsning
    ///   O'RTASIDA bo'ladi va ishtirokchilar allaqachon xonada.
    ///
    /// ⚠️ Hali boshlanmagan dars (<c>EndsAt</c> — <c>null</c>, ustoz
    ///    oldinroq kirmoqchi) uchun REJADAGI tugash vaqti ishlatiladi.
    /// </summary>
    private static TimeSpan JoinTokenTtl(LiveSession session, DateTimeOffset now)
    {
        var endsAt = session.EndsAt ?? session.ScheduledEnd;
        var ttl = endsAt - now + JoinTokenGrace;

        if (ttl < MinJoinTokenTtl) return MinJoinTokenTtl;

        return ttl > MaxJoinTokenTtl ? MaxJoinTokenTtl : ttl;
    }

    /// <summary>
    /// Ishtirokchining mikrofon/kamerasini O'CHIRISH (2026-09-09).
    ///
    /// ★ RUXSAT — <see cref="IsHost(LiveSession, User)"/> bilan AYNI qoida:
    ///   darsni boshlay oladigan odam uni tartibga ham sola oladi. O'quvchi
    ///   uchun 403 — atributdagi rol darvozasi bo'lsa ham, "aynan SHU
    ///   dars" tekshiruvi shu yerda (begona guruh ustozi ham 403 oladi).
    ///
    /// ★ NISHON O'QUVCHI BO'LISHI SHART EMAS — kurator ham o'chirilishi
    ///   mumkin (masalan, mikrofoni shovqin berayotgan bo'lsa). Faqat
    ///   O'ZINI o'chirish rad etiladi: buning uchun o'z tugmasi bor va
    ///   server aylanma yo'li chalkashlik tug'diradi.
    ///
    /// ★ NATIJA XATO BO'LSA 409: "o'quvchi xonada emas" — yarim soniya
    ///   oldin chiqib ketgan bo'lishi mumkin, bu SERVER xatosi emas.
    /// </summary>
    public async Task MuteParticipantAsync(
        long sessionId,
        long targetUserId,
        ParticipantMediaSource source,
        long actorId,
        CancellationToken ct = default)
    {
        var (session, actor) = await LoadAndAuthorizeAsync(sessionId, actorId, ct);

        if (!IsHost(session, actor))
            throw new ForbiddenException("Ishtirokchilarni faqat darsning ustozi boshqara oladi.");

        if (session.Status != SessionStatus.Live)
            throw new ConflictException("Dars hozir jonli emas.");

        if (targetUserId == actorId)
            throw new ConflictException("O'z mikrofoningiz/kamerangizni pastki paneldan o'chiring.");

        var result = await roomControl.MuteTrackAsync(
            session.RoomName,
            targetUserId.ToString(CultureInfo.InvariantCulture),
            source,
            ct);

        if (!result.Succeeded)
            throw new ConflictException(result.Error ?? "Video xizmati amalni bajarmadi.");
    }

    /// <summary>
    /// O'quvchini jonli darsdan CHIQARISH (2026-10-31).
    ///
    /// ★ RUXSAT — <see cref="MuteParticipantAsync"/> bilan AYNI (host).
    /// ★ FAQAT O'QUVCHI: xodimni (kurator, boshqa ustoz, kuzatuvchi admin)
    ///   chiqarib bo'lmaydi — ular darsni boshqarish huquqiga ega va
    ///   "bir-birini chiqarish" chalkashlikdan boshqa narsa bermaydi.
    /// ★ TARTIB: AVVAL belgi (qayta token yo'q), KEYIN uzish. Teskarisi
    ///   bo'lsa o'quvchi uzilgan lahzada yangi token olib qaytib kirardi.
    /// ⚠️ Eski token bekor bo'lmaydi (LiveKit cheklovi) — izoh:
    ///   <see cref="ILiveKitRoomControl.RemoveParticipantAsync"/>.
    /// </summary>
    public async Task RemoveParticipantAsync(
        long sessionId,
        long targetUserId,
        long actorId,
        CancellationToken ct = default)
    {
        var (session, actor) = await LoadAndAuthorizeAsync(sessionId, actorId, ct);

        if (!IsHost(session, actor))
            throw new ForbiddenException("Ishtirokchilarni faqat darsning ustozi boshqara oladi.");

        if (session.Status != SessionStatus.Live)
            throw new ConflictException("Dars hozir jonli emas.");

        if (targetUserId == actorId)
            throw new ConflictException("O'zingizni darsdan chiqara olmaysiz.");

        var targetRole = await db.Users.AsNoTracking()
            .Where(u => u.Id == targetUserId)
            .Select(u => (UserRole?)u.Role)
            .FirstOrDefaultAsync(ct);

        if (targetRole is null)
            throw new NotFoundException("Foydalanuvchi", targetUserId);

        if (targetRole != UserRole.Student)
            throw new ConflictException("Darsdan faqat o'quvchini chiqarish mumkin.");

        await LiveRoomRemoval.MarkRemovedAsync(cache, sessionId, targetUserId, ct);

        var identity = targetUserId.ToString(CultureInfo.InvariantCulture);

        // Ichki guruhda bo'lsa — u yerdan ham (o'quvchi bir vaqtda faqat
        // bittasida, lekin ikkalasini so'rash arzon va idempotent).
        var breakouts = await cache.GetAsync<BreakoutState>(BreakoutService.StateKey(sessionId), ct);

        if (breakouts?.Rooms.FirstOrDefault(r => r.StudentIds.Contains(targetUserId)) is { } room)
        {
            await roomControl.RemoveParticipantAsync(
                BreakoutService.RoomName(session.RoomName, room.Number), identity, ct);
        }

        var result = await roomControl.RemoveParticipantAsync(session.RoomName, identity, ct);

        LiveSessionLog.ParticipantRemoved(logger, sessionId, targetUserId, actorId);

        if (!result.Succeeded)
            throw new ConflictException(result.Error ?? "Video xizmati amalni bajarmadi.");
    }

    // ---------------------------------------------------------------- klient diagnostikasi

    /// <summary>
    /// Bir so'rovdagi eng ko'p hodisa soni. Satr chegaralari (quyida) SHARTNOMA
    /// qismi — frontend ham ularni biladi (<see cref="LiveSessionClientEvent"/>).
    /// </summary>
    private const int MaxClientEventsPerRequest = 50;

    private const int MaxClientUserAgentLength = 300;
    private const int MaxClientPlatformLength = 40;
    private const int MaxClientEventTypeLength = 40;
    private const int MaxClientReasonLength = 60;
    private const int MaxClientDetailLength = 200;
    private const int MaxClientVisibilityLength = 16;
    private const int MaxClientNetworkLength = 16;

    /// <summary>
    /// Brauzerning jonli darsdagi diagnostika hodisalarini LOGGA yozadi
    /// (2026-09-14). Nima uchun kerakligi —
    /// <see cref="LiveSessionClientEventsRequest"/> izohida.
    ///
    /// ★ RUXSAT — <see cref="CreateJoinTokenAsync"/> bilan AYNI
    ///   <c>LoadAndAuthorizeAsync</c>: begona o'quvchi (403) boshqa guruh
    ///   darsining logiga yozib, tergovni chalg'ita olmasin.
    ///
    /// 🔴 TOKENDAGI QOLGAN IKKI DARVOZA ATAYLAB YO'Q:
    ///   • dars holati — klient to'plangan hodisalarni dars TUGAGAN zahoti
    ///     yuboradi, ya'ni eng qimmatli qatorlar (oxirgi uzilish) 409 bilan
    ///     yo'qolardi;
    ///   • qarzdorlik — u xonaga KIRISH kaliti, bu esa faqat log. Aynan
    ///     bloklangan o'quvchining "nega kira olmadim" hodisasi ham kerak.
    ///
    /// ★ AVVAL BUTUN PAKET TEKSHIRILADI, KEYIN YOZILADI: yaroqsiz hodisa
    ///   paketning yarmini logga yozib 400 qaytarsa, klient qayta yuborganda
    ///   o'sha yarmi IKKI marta yozilardi.
    /// </summary>
    public async Task RecordClientEventsAsync(
        long sessionId,
        LiveSessionClientEventsRequest request,
        long userId,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var (session, user) = await LoadAndAuthorizeAsync(sessionId, userId, ct);

        var events = NormalizeClientEvents(request.Events);

        var isHost = IsHost(session, user);
        var role = user.Role.ToString();
        var serverAt = clock.GetUtcNow();
        var telegram = request.Client?.Telegram;
        var platform = CleanClientText(request.Client?.Platform, MaxClientPlatformLength);
        var userAgent = CleanClientText(request.Client?.UserAgent, MaxClientUserAgentLength);

        // ★ NOMLI ARGUMENTLAR: ketma-ket 8 ta `string?`/`bool?` — pozitsiya
        //   adashsa log JIMGINA yolg'on gapirardi (`Map` dagi AYNI ehtiyot).
        foreach (var e in events)
        {
            LiveSessionClientLog.ClientEvent(
                logger,
                sessionId: session.Id,
                userId: user.Id,
                role: role,
                isHost: isHost,
                eventType: e.Type,
                reason: e.Reason,
                detail: e.Detail,
                visibility: e.Visibility,
                online: e.Online,
                network: e.Network,
                attempt: e.Attempt,
                micOn: e.MicOn,
                cameraOn: e.CameraOn,
                clientAt: e.At,
                serverAt: serverAt,
                telegram: telegram,
                platform: platform,
                userAgent: userAgent);
        }
    }

    /// <summary>
    /// Paketni tekshiradi va har hodisaning satrlarini tozalaydi.
    ///
    /// ★ 400 FAQAT TUZILMA BUZILGANDA (soni, <c>type</c>, <c>at</c>) —
    ///   uzun satr esa qirqiladi. Telemetriya klientning xatosi tufayli
    ///   emas, faqat ma'nosiz bo'lganda rad etilsin.
    /// </summary>
    private static List<ClientEventRow> NormalizeClientEvents(
        IReadOnlyList<LiveSessionClientEvent>? events)
    {
        if (events is null || events.Count == 0)
            throw Invalid("events", "Kamida bitta hodisa yuborilishi shart.");

        if (events.Count > MaxClientEventsPerRequest)
            throw Invalid("events", $"Bir so'rovda {MaxClientEventsPerRequest} tadan ortiq hodisa yuborilmasin.");

        var rows = new List<ClientEventRow>(events.Count);

        for (var i = 0; i < events.Count; i++)
        {
            // JSON'dagi `null` element ham "tur yo'q" deb rad etiladi.
            if (events[i] is not { } e
                || CleanClientText(e.Type, MaxClientEventTypeLength) is not { } type)
                throw Invalid(ClientEventField(i, "type"), "Hodisa turi ko'rsatilishi shart.");

            if (e.At is not { } at)
                throw Invalid(ClientEventField(i, "at"), "Hodisa vaqti ko'rsatilishi shart.");

            rows.Add(new ClientEventRow(
                type,
                at,
                CleanClientText(e.Reason, MaxClientReasonLength),
                CleanClientText(e.Detail, MaxClientDetailLength),
                CleanClientText(e.Visibility, MaxClientVisibilityLength),
                e.Online,
                CleanClientText(e.Network, MaxClientNetworkLength),
                e.Attempt,
                e.MicOn,
                e.CameraOn));
        }

        return rows;

        static string ClientEventField(int index, string name) =>
            string.Create(CultureInfo.InvariantCulture, $"events[{index}].{name}");
    }

    /// <summary>
    /// Klient satrini LOGGA yozishga tayyorlaydi. Bo'sh natija — <c>null</c>.
    ///
    /// ★ BOSHQARUV BELGILARI (<c>\r</c>, <c>\n</c>, <c>\t</c>, U+2028/2029)
    ///   BO'SHLIQQA almashtiriladi: dev'dagi matnli logda <c>\n</c> soxta
    ///   log qatori yasay olardi. So'z chegarasi saqlanadi — "xato\nsabab"
    ///   "xatosabab" ga yopishib qolmasin.
    ///
    /// ★ FORMAT BELGILARI (U+202E kabi yo'nalish almashtirgichlar, nol
    ///   kenglikdagilar) butunlay OLIB TASHLANADI: ular log o'quvchiga
    ///   matnni teskari ko'rsatib chalg'ita oladi, o'zi esa ma'no tashimaydi.
    ///
    /// ★ QIRQISH TOZALASHDAN KEYIN va emoji'ni ikkiga bo'lmasdan —
    ///   <see cref="MessageText.NormalizeOptional"/> (yolg'iz surrogat sababi
    ///   o'sha yerda).
    /// </summary>
    private static string? CleanClientText(string? raw, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;

        var buffer = new StringBuilder(raw.Length);

        foreach (var c in raw)
        {
            switch (char.GetUnicodeCategory(c))
            {
                case UnicodeCategory.Control:
                case UnicodeCategory.LineSeparator:
                case UnicodeCategory.ParagraphSeparator:
                    buffer.Append(' ');
                    break;

                case UnicodeCategory.Format:
                    break;

                default:
                    buffer.Append(c);
                    break;
            }
        }

        var text = MessageText.NormalizeOptional(buffer.ToString(), maxLength);

        return text.Length == 0 ? null : text;
    }

    public async Task<IReadOnlyList<ChatMessageDto>> GetRecentMessagesAsync(
        long sessionId, long userId, int take = 50, CancellationToken ct = default)
    {
        await LoadAndAuthorizeAsync(sessionId, userId, ct);

        take = Math.Clamp(take, 1, 200);

        var rows = await db.ChatMessages
            .AsNoTracking()
            .Where(m => m.SessionId == sessionId)
            .OrderByDescending(m => m.Id)
            .Take(take)
            .ToListAsync(ct);

        rows.Reverse();     // eski -> yangi tartibda qaytaramiz

        return rows
            .Select(m => new ChatMessageDto(m.Id, m.SenderId, m.SenderName, m.Body, m.SentAt))
            .ToList();
    }

    public async Task RegisterJoinAsync(long sessionId, long userId, CancellationToken ct = default)
    {
        var (session, user) = await LoadAndAuthorizeAsync(sessionId, userId, ct);

        // Davomat faqat TINGLOVCHIGA: host ham, kuzatuvchi xodim ham yozilmaydi.
        // Tinglovchi — o'quvchi, ustozlar guruhida esa ustoz/kurator (2026-11-30).
        if (IsHost(session, user) || IsObserver(session, user)) return;

        var staffLesson = session.Group is { IsStaffGroup: true };
        if (staffLesson == (user.Role == UserRole.Student)) return;

        // ════════════════════════════════════════════════════════════════
        // 🔴 DAVOMAT FAQAT JONLI DARSDA (2026-10-22)
        //
        // Hub'ga ulanish ilgari dars holatidan qat'i nazar davomat yozardi:
        // darsni o'tkazib yuborgan o'quvchi dars TUGAGANDAN keyin hub'ga
        // ulanib, yakuniy "Absent" ini "Present" ga aylantira olardi
        // (`Finalize` qayta ishlamaydi). Rejalashtirilgan darsga erta kirish
        // esa soatni dars boshlanmasdan yurgizardi.
        //
        // ★ Hub'ga ulanish O'ZI to'silmaydi: erta kirgan o'quvchi xonada
        //   kutadi va `SessionStarted` ni oladi. U kutayotgan paytda dars
        //   boshlansa, davomati `StartAsync` da yoziladi.
        // ════════════════════════════════════════════════════════════════
        if (session.Status != SessionStatus.Live) return;

        // To'lov bloki LiveKit tokeni yo'lida bor edi, hub yo'lida yo'q edi:
        // video ko'ra olmaydigan qarzdor o'quvchi "Present" bo'lib qolardi.
        // Xodimning to'lov hisobi yo'q — ustozlar darsida tekshirilmaydi.
        if (!staffLesson)
        {
            var block = await paymentBlock.EvaluateAsync(userId, PaymentBlockScope.Live, ct);
            if (block.Blocked) return;
        }

        await RegisterJoinCoreAsync(sessionId, userId, ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Davomat qatorini topadi (yoki yaratadi) va kirishni yozadi. Saqlamaydi.</summary>
    private async Task RegisterJoinCoreAsync(long sessionId, long studentId, CancellationToken ct)
    {
        var att = await db.Attendances
            .AsTracking()
            .FirstOrDefaultAsync(a => a.SessionId == sessionId && a.StudentId == studentId, ct);

        if (att is null)
        {
            att = new Attendance { SessionId = sessionId, StudentId = studentId };
            db.Attendances.Add(att);
        }

        att.RegisterJoin(clock.GetUtcNow());
    }

    /// <summary>
    /// Dars boshlanganda xonada KUTIB TURGAN o'quvchilarning davomatini ochadi.
    ///
    /// ★ NEGA KERAK: davomat endi faqat jonli darsda yoziladi
    /// (<see cref="RegisterJoinAsync"/>), o'quvchi esa xonaga 15 daqiqa
    /// oldin kira oladi. Bu chaqiruvsiz erta kelgan o'quvchi — eng
    /// intizomlisi — "Absent" bo'lib qolardi.
    ///
    /// Xato darsni boshlashni TO'XTATMAYDI: dars allaqachon jonli; xato
    /// faqat logga yoziladi va o'quvchi qayta ulanganda davomat baribir ochiladi.
    /// </summary>
    private async Task RegisterWaitingStudentsAsync(LiveSession session, CancellationToken ct)
    {
        try
        {
            var present = await presence.ListAsync(session.Id, ct);

            // ★ USTOZLAR DARSI (2026-11-30): kutayotganlar — tinglovchi xodimlar.
            if (session.Group is { IsStaffGroup: true })
            {
                var presentIds = present.Select(e => e.UserId).ToHashSet();
                var participants = await db.StaffGroupMembers.AsNoTracking()
                    .Where(m => m.GroupId == session.GroupId && presentIds.Contains(m.UserId))
                    .Select(m => m.UserId)
                    .ToListAsync(ct);

                foreach (var participantId in participants)
                    await RegisterJoinCoreAsync(session.Id, participantId, ct);

                await db.SaveChangesAsync(ct);
                return;
            }

            var studentIds = present
                .Where(e => string.Equals(e.Role, nameof(UserRole.Student), StringComparison.Ordinal))
                .Select(e => e.UserId)
                .ToHashSet();

            if (studentIds.Count == 0) return;

            // Hali ham a'zo va faol bo'lganlargina — presence yozuvi eskirgan bo'lishi mumkin.
            var members = await db.GroupMembers.AsNoTracking()
                .Where(GroupMembershipScope.ActiveIn(session.GroupId))
                .Where(m => studentIds.Contains(m.StudentId))
                .Select(m => m.StudentId)
                .Distinct()
                .ToListAsync(ct);

            foreach (var studentId in members)
            {
                var block = await paymentBlock.EvaluateAsync(studentId, PaymentBlockScope.Live, ct);
                if (!block.Blocked)
                    await RegisterJoinCoreAsync(session.Id, studentId, ct);
            }

            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LiveSessionLog.WaitingAttendanceFailed(logger, ex, session.Id);
        }
    }

    public async Task RegisterLeaveAsync(long sessionId, long userId, CancellationToken ct = default)
    {
        var att = await db.Attendances
            .AsTracking()
            .FirstOrDefaultAsync(a => a.SessionId == sessionId && a.StudentId == userId, ct);

        if (att is null) return;

        att.RegisterLeave(clock.GetUtcNow());
        await db.SaveChangesAsync(ct);
    }

    // ---------------------------------------------------------------- ichki yordamchi

    /// <summary>
    /// Foydalanuvchini yuklaydi va hisob FAOL ekanini tekshiradi.
    ///
    /// ★ `IsActive` tekshiruvi ilgari shu servisda TUSHIB QOLGAN edi (kurs,
    /// vazifa va guruh servislarida bor edi). Natijada o'chirilgan o'quvchi
    /// eski kirish tokeni bilan jonli darsga LiveKit tokeni olib, video/audio
    /// efirga chiqa olardi — jonli tekshiruvda isbotlangan.
    ///
    /// Asosiy himoya endi markaziy (`OnTokenValidated` da sessiya versiyasi
    /// tekshiriladi); bu yerdagi tekshiruv ikkinchi qatlam: kelajakda kimdir
    /// servisni boshqa yo'l bilan chaqirsa ham qoida saqlanadi.
    /// </summary>
    private async Task<User> LoadUserAsync(long userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
            ?? throw new NotFoundException(nameof(User), userId);

        if (!user.IsActive)
            throw new ForbiddenException("Profilingiz faol emas.");

        return user;
    }

    /// <summary>Darsni yuklaydi va foydalanuvchining unga kirish huquqini tekshiradi.</summary>
    private async Task<(LiveSession Session, User User)> LoadAndAuthorizeAsync(
        long sessionId, long userId, CancellationToken ct, bool tracking = false)
    {
        var query = db.LiveSessions.Include(s => s.Group).AsQueryable();
        query = tracking ? query.AsTracking() : query.AsNoTracking();

        var session = await query.FirstOrDefaultAsync(s => s.Id == sessionId, ct)
            ?? throw new NotFoundException(nameof(LiveSession), sessionId);

        var user = await LoadUserAsync(userId, ct);

        if (IsHost(session, user) || IsObserver(session, user)) return (session, user);

        // ★ KURATOR GURUHI HISOBGA OLINADI (2026-08-18 da to'g'rilandi):
        //   ilgari bu yerda faqat `m.GroupId == session.GroupId` edi,
        //   `EnqueueSessionStartedAsync` esa kengaytirilgan qoidadan
        //   foydalanardi. Natijada bog'langan ustoz guruhi o'quvchisi
        //   "Darsingiz boshlandi" xabarini olar, lekin kirmoqchi
        //   bo'lganda "ruxsatingiz yo'q" degan 403 olardi.
        //   Qoida endi bitta joyda — `GroupMembershipScope`.
        // ★ USTOZLAR GURUHI (2026-11-30): tinglovchilar alohida jadvalda.
        var isMember = session.Group is { IsStaffGroup: true }
            ? await db.StaffGroupMembers.AsNoTracking()
                .AnyAsync(m => m.GroupId == session.GroupId && m.UserId == userId, ct)
            : await db.GroupMembers.AsNoTracking()
                .Where(GroupMembershipScope.ActiveIn(session.GroupId))
                .AnyAsync(m => m.StudentId == userId, ct);

        if (!isMember)
            throw new ForbiddenException("Bu darsga ruxsatingiz yo'q.");

        if (session.Group is { IsActive: false })
            throw new ForbiddenException("Guruh arxivlangan.");

        return (session, user);
    }

    private static bool IsHost(LiveSession session, User user) =>
        IsHost(user, session.HostId, session.Type, session.Group?.TeacherId, session.Group?.AssistantId);

    /// <summary>
    /// Eskirgan host — guruhning HOZIRGI xodimi darsni boshlaganda (2026-11-30).
    ///
    /// Darsda guruhning eski ustozi yozilib qolgan bo'lsa (ustoz almashtirilgan,
    /// jadval yangilanishi bu darsni o'tkazib yuborgan), guruhning hozirgi
    /// ustozi darsni ocha olmasdi va kuzatuvchi bo'lib kirardi. Bunday holatda
    /// host shu yerda tuzatiladi.
    ///
    /// 🔴 O'RINBOSAR DARSIGA TEGILMAYDI: <c>OriginalHostId</c> to'ldirilgan
    ///    bo'lsa, host ATAYLAB tayinlangan — asl ustoz kuzatuvchi bo'lib qoladi.
    /// </summary>
    private static void HealStaleHost(LiveSession session, User user)
    {
        if (session.Status != SessionStatus.Scheduled) return;
        if (session.OriginalHostId is not null) return;
        if (session.HostId is null || session.HostId == user.Id) return;

        var groupHost = session.Type == SessionType.Assistant
            ? session.Group?.AssistantId
            : session.Group?.TeacherId;
        if (groupHost != user.Id) return;

        session.HostId = user.Id;
    }

    /// <summary>
    /// Darsga KUZATUVCHI bo'lib kira oladigan xodim (2026-10-22, loyiha egasi
    /// qarori): o'quv bo'limi va administrator, guruhning ikkinchi xodimi
    /// (ustoz darsida kurator, kurator darsida ustoz) va o'rinbosar tayinlangan
    /// darsning asl ustozi. Kuzatuvchi ko'radi va eshitadi, lekin efirga
    /// chiqmaydi va darsni boshqarmaydi (yakunlash, mikrofon o'chirish).
    /// </summary>
    private static bool IsObserver(LiveSession session, User user) =>
        !IsHost(session, user)
        && (user.Role is UserRole.Admin or UserRole.Academic or UserRole.Methodist
            || session.Group?.TeacherId == user.Id
            || session.Group?.AssistantId == user.Id
            || session.OriginalHostId == user.Id);

    /// <summary>
    /// Darsni boshlash/yakunlash REST orqali: dars ustozi yoki o'quv
    /// bo'limi/administrator (boshqaruv panelidan va avto-yakunlash fon
    /// vazifasi — u tizim administratori nomidan ishlaydi). Xona ICHIDAGI
    /// boshqaruv tugmalari esa faqat ustozda (`LiveSessionDto.IsHost`).
    /// </summary>
    private static bool CanManage(LiveSession session, User user) =>
        IsHost(session, user) || user.Role is UserRole.Admin or UserRole.Academic;

    /// <summary>
    /// "Host" qoidasi — entity YUKLANMAGAN holat uchun ham.
    ///
    /// Kalendar darslarni to'liq entity sifatida emas, tor proyeksiya
    /// bilan o'qiydi (faqat kerakli ustunlar), shuning uchun qoida
    /// navigatsiyaga emas, ID'larga tayanadi. Ikki nusxa bo'lmasin deb
    /// entity'li variant ham shu metodni chaqiradi.
    /// </summary>
    /// <remarks>
    /// ★ 2026-10-22 (loyiha egasi qarori): host — FAQAT darsni olib
    /// boradigan BITTA xodim (<see cref="HostUserId"/> bilan bir xil qoida).
    /// Ilgari guruhning ikkala xodimi va har qanday Admin/Academic host edi:
    /// kurator ustoz darsini yakunlay olar, o'quv bo'limi esa efirga to'liq
    /// huquq bilan chiqardi. O'rinbosar tayinlangach asl ustoz ham host
    /// bo'lib qolardi. Endi qolganlar — kuzatuvchi (<see cref="IsObserver"/>).
    /// </remarks>
    private static bool IsHost(User user, long? hostId, SessionType type, long? teacherId, long? assistantId) =>
        (hostId ?? (type == SessionType.Assistant ? assistantId : teacherId)) == user.Id;

    /// <summary>
    /// Rol bo'yicha ko'rinish filtri — <see cref="ListForUserAsync"/> va
    /// <see cref="GetCalendarAsync"/> uchun YAGONA qoida.
    ///
    /// NIMA UCHUN AJRATILDI: ikki ro'yxat ikki xil filtrga ega bo'lsa,
    /// bittasida a'zolik tekshiruvi zaifroq qolishi mumkin edi — ya'ni
    /// kalendarda begona guruh darslari ko'rinib qolardi.
    /// </summary>
    private IQueryable<LiveSession> ScopeByRole(IQueryable<LiveSession> query, User user) =>
        user.Role switch
        {
            // ★ METODIST HAMMA DARSNI KO'RADI (2026-11-30): u tahlilchi ham —
            //   ustozlarning o'quvchilar bilan darslarini kuzatadi.
            UserRole.Admin or UserRole.Academic or UserRole.Methodist => query,

            // ★ `HostId` HAM TEKSHIRILADI (2026-08-18 da qo'shildi):
            //   o'rinbosar ustoz guruhning na ustozi, na kuratori —
            //   `AssignSubstitute` FAQAT `LiveSession.HostId` ni
            //   almashtiradi. Bunsiz taklifni QABUL QILGAN ustoz darsni
            //   "Darslarim", "Bosh sahifa" va darslar jadvalida umuman
            //   ko'rmasdi, holbuki `LoadAndAuthorizeAsync` dagi `IsHost`
            //   uni allaqachon o'tkazib yuborardi — ya'ni RO'YXAT va
            //   RUXSAT bir-biriga zid javob berardi (dars faqat
            //   to'g'ridan-to'g'ri manzil bilan ochilardi).
            UserRole.Teacher or UserRole.Assistant =>
                query.Where(s => s.Group!.TeacherId == user.Id
                    || s.Group!.AssistantId == user.Id
                    || s.HostId == user.Id
                    // ★ Ustozlar guruhining tinglovchisi o'sha darslarni ham
                    //   o'z jadvalida ko'radi (2026-11-30).
                    || db.StaffGroupMembers.Any(m => m.GroupId == s.GroupId && m.UserId == user.Id)),

            // ★ Ikki shox — `GroupMembershipScope` dagi AYNI qoida
            //   (bu yerda `s.GroupId` USTUN bo'lgani uchun ifoda
            //   qo'lda yozilgan, sabab o'sha sinf izohida). Bunsiz
            //   o'quvchi kurator darsini jadvalida umuman ko'rmasdi.
            _ => query.Where(s => db.GroupMembers.Any(m =>
                    (m.GroupId == s.GroupId || m.Group!.CuratorGroupId == s.GroupId) &&
                    m.StudentId == user.Id &&
                    m.Status == MemberStatus.Active)),
        };

    /// <summary>
    /// "Darsingiz boshlandi" xabarini guruh o'quvchilariga NAVBATGA qo'yadi.
    ///
    /// ★ KURATOR GURUHI HISOBGA OLINADI: unda o'quvchilar to'g'ridan-to'g'ri
    /// a'zo BO'LMAYDI — ular bog'langan ustoz guruhlaridan keladi
    /// (<c>Group.CuratorGroupId</c>). Shu sababli ikki shoxli shart —
    /// `GetStatsAsync` dagi a'zo sanog'i bilan AYNI naqsh.
    ///
    /// ★ FAQAT TELEGRAM'I ULANGANLAR: `RecipientAddress` — `chat_id`.
    /// Ulanmagan o'quvchiga navbat qatori yozish ma'nosiz bo'lardi
    /// (u hech qachon yetkazilmasdi va navbatda "Failed" bo'lib qolardi).
    ///
    /// ★ TAKRORGA QARSHI KALIT `session + student`: ustoz "Boshlash" ni
    /// ikki marta bossa (brauzer qotib qolgani uchun), ikkinchi urinishda
    /// `LiveSession.Start` idempotent ishlaydi va bu yerdagi kalit ham
    /// ikkinchi xabarni TO'SADI — o'quvchi bitta xabar oladi.
    /// </summary>
    private async Task EnqueueSessionStartedAsync(LiveSession session, CancellationToken ct)
    {
        // ★ USTOZLAR DARSI (2026-11-30): xabar tinglovchi xodimlarga.
        var recipients = session.Group is { IsStaffGroup: true }
            ? await db.StaffGroupMembers
                .AsNoTracking()
                .Where(m => m.GroupId == session.GroupId
                    && m.User!.IsActive
                    && m.User.TelegramId != null)
                .Select(m => new { StudentId = m.UserId, TelegramId = m.User!.TelegramId!.Value })
                .Distinct()
                .ToListAsync(ct)
            : await db.GroupMembers
                .AsNoTracking()
                .Where(m => m.Status == MemberStatus.Active
                    && (m.GroupId == session.GroupId
                        || (m.Group!.CuratorGroupId == session.GroupId))
                    && m.Student!.IsActive
                    && m.Student.TelegramId != null)
                .Select(m => new { m.StudentId, TelegramId = m.Student!.TelegramId!.Value })
                .Distinct()
                .ToListAsync(ct);

        if (recipients.Count == 0) return;

        var groupName = session.Group?.Name
            ?? await db.Groups.AsNoTracking()
                .Where(g => g.Id == session.GroupId)
                .Select(g => g.Name)
                .FirstOrDefaultAsync(ct)
            ?? string.Empty;

        var body = TelegramTemplates.SessionStartedText(groupName, session.Title);

        foreach (var recipient in recipients)
        {
            await outbox.EnqueueAsync(
                new NotificationRequest
                {
                    Channel = NotificationChannel.Telegram,
                    RecipientUserId = recipient.StudentId,
                    RecipientAddress = recipient.TelegramId.ToString(CultureInfo.InvariantCulture),
                    TemplateKey = TelegramTemplates.SessionStarted,
                    Body = body,
                    IdempotencyKey = $"session_started:{session.Id}:{recipient.StudentId}",
                },
                ct);
        }
    }

    private static LiveSessionDto Map(
        LiveSession s,
        bool isHost,
        string? hostName,
        int studentCount = 0,
        int? onlineCount = null) => new(
        s.Id,
        s.GroupId,
        s.Group?.Name ?? string.Empty,
        s.Title,
        s.Type.ToString(),
        s.Status.ToString(),
        s.ScheduledStart,
        s.ScheduledEnd,
        s.ActualStart,
        s.EndsAt,
        isHost,
        hostName,

        // ★ NOMLI ARGUMENT: yuqorida ketma-ket `bool`/`string?` turgan
        //   joyda pozitsiyani almashtirib yuborish JIMGINA xato beradi
        //   (`GroupService.Map` dagi AYNI ehtiyot chorasi).
        StudentCount: studentCount,
        OnlineCount: onlineCount,

        // Ustozlar guruhi darsi (2026-11-30): xonada ustoz/kurator tinglovchi.
        IsStaffLesson: s.Group?.IsStaffGroup ?? false,
        ReopenableUntil: s.ReopenableUntil);

    /// <summary>
    /// Guruhdagi FAOL o'quvchilar sonini darslar bo'yicha bir so'rovda
    /// oladi (2026-08-18).
    ///
    /// ★ KURATOR GURUHI: a'zolar bevosita yo'q — ular bog'langan ustoz
    /// guruhlaridan sanaladi (`GetStatsAsync` dagi AYNI shart).
    /// </summary>
    private async Task<Dictionary<long, int>> CountStudentsAsync(
        List<LiveSession> sessions, CancellationToken ct)
    {
        if (sessions.Count == 0) return [];

        var groupIds = sessions.Select(s => s.GroupId).Distinct().ToList();

        var rows = await db.Groups
            .AsNoTracking()
            .Where(g => groupIds.Contains(g.Id))
            .Select(g => new
            {
                g.Id,
                Count = db.GroupMembers.Count(m => m.Status == MemberStatus.Active
                    && (m.GroupId == g.Id
                        || (g.Type == GroupType.Curator && m.Group!.CuratorGroupId == g.Id))),
            })
            .ToListAsync(ct);

        return rows.ToDictionary(x => x.Id, x => x.Count);
    }

    /// <summary>
    /// HOZIR xonada turganlar soni — FAQAT jonli darslar uchun.
    ///
    /// ★ NIMA UCHUN FAQAT JONLI: har son bitta Redis chaqiruvi
    /// (<c>HLEN</c>). Rejalashtirilgan 100 ta dars uchun ham so'ralsa,
    /// ro'yxat 100 ta keraksiz chaqiruvga aylanardi — jonli darslar esa
    /// odatda 0–3 ta.
    ///
    /// ⚠️ XATO YUTILADI: Redis ishlamay qolsa ro'yxat OCHILISHDA DAVOM
    /// ETADI, faqat "hozir nechta" ustuni bo'sh bo'ladi. Yordamchi
    /// ko'rsatkich uchun butun sahifani yiqitish mumkin emas.
    /// </summary>
    private async Task<Dictionary<long, int>> CountOnlineAsync(
        List<LiveSession> sessions, CancellationToken ct)
    {
        var result = new Dictionary<long, int>();

        foreach (var session in sessions.Where(s => s.Status == SessionStatus.Live))
        {
            try
            {
                result[session.Id] = await presence.CountAsync(session.Id, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LiveSessionLog.PresenceUnavailable(logger, ex, session.Id);
            }
        }

        return result;
    }

    private async Task<string?> ResolveHostNameAsync(LiveSession s, CancellationToken ct)
    {
        var id = HostUserId(s);
        if (id is null) return null;

        return await db.Users.AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => u.FullName)
            .FirstOrDefaultAsync(ct);
    }

    private static ValidationException Invalid(string field, string message) =>
        new(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [message] });

    /// <summary>Darslar jadvali sahifasining eng katta hajmi.</summary>
    private const int MaxStatsPageSize = 100;

    /// <summary>
    /// Darslar jadvalining tor proyeksiyasi (butun entity tortilmaydi).
    ///
    /// ★ <see cref="CalendarRow"/> DAN ALOHIDA: bu yerda ikkita SANOQ va
    /// <c>ActualEnd</c> bor, kalendarda esa o'quvchining O'Z davomati.
    /// Bitta umumiy qatorga birlashtirilsa, kalendar so'rovi hech kimga
    /// kerak bo'lmagan ikkita korrelyatsion <c>COUNT</c> ni har oyning har
    /// darsi uchun hisoblardi.
    /// </summary>
    private sealed record StatsRow(
        long Id,
        long GroupId,
        string GroupName,
        string? Title,
        SessionType Type,
        SessionStatus Status,
        long? HostId,
        long? TeacherId,
        long? AssistantId,
        DateTimeOffset ScheduledStart,
        DateTimeOffset ScheduledEnd,
        DateTimeOffset? ActualStart,
        DateTimeOffset? ActualEnd,
        int StudentCount,
        int AttendedCount,
        SessionReviewVerdict? ReviewVerdict);

    /// <summary>
    /// Tekshirilgan va tozalangan klient hodisasi — <c>Type</c> va <c>At</c>
    /// endi nullable EMAS, ya'ni log metodiga "yo'q" qiymat yetib bormaydi.
    /// </summary>
    private sealed record ClientEventRow(
        string Type,
        DateTimeOffset At,
        string? Reason,
        string? Detail,
        string? Visibility,
        bool? Online,
        string? Network,
        int? Attempt,
        bool? MicOn,
        bool? CameraOn);

    /// <summary>Kalendar so'rovining tor proyeksiyasi (butun entity tortilmaydi).</summary>
    private sealed record CalendarRow(
        long Id,
        long GroupId,
        string GroupName,
        string? Title,
        SessionType Type,
        SessionStatus Status,
        long? HostId,
        long? TeacherId,
        long? AssistantId,
        AttendanceStatus? MyAttendance,
        DateTimeOffset ScheduledStart,
        DateTimeOffset ScheduledEnd);
}

/// <summary>Manba-generatsiyali log metodlari (CA1848).</summary>
internal static partial class LiveSessionLog
{
    /// <summary>
    /// Presence (Redis) javob bermadi — ro'yxat baribir ochiladi, faqat
    /// "hozir nechta kishi" ustuni bo'sh qoladi (sabab `CountOnlineAsync`
    /// izohida).
    /// </summary>
    [LoggerMessage(
        EventId = 6500,
        Level = LogLevel.Warning,
        Message = "Xonadagilar sonini olib bo'lmadi (presence): dars={SessionId}")]
    internal static partial void PresenceUnavailable(ILogger logger, Exception exception, long sessionId);

    /// <summary>Dars boshlandi, lekin xonada kutganlarning davomati ochilmadi.</summary>
    [LoggerMessage(
        EventId = 6590,
        Level = LogLevel.Warning,
        Message = "Kutayotgan o'quvchilar davomatini ochib bo'lmadi: dars={SessionId}")]
    internal static partial void WaitingAttendanceFailed(ILogger logger, Exception exception, long sessionId);

    /// <summary>Dars yakunlandi, presence ro'yxati tozalanmadi (TTL baribir tozalaydi).</summary>
    [LoggerMessage(
        EventId = 6591,
        Level = LogLevel.Warning,
        Message = "Dars yakunida presence tozalanmadi: dars={SessionId}")]
    internal static partial void PresenceClearFailed(ILogger logger, Exception exception, long sessionId);

    /// <summary>Dars yakunida LiveKit xonasini yopishda kutilmagan xato (xona 5 daqiqada o'zi yopiladi).</summary>
    [LoggerMessage(
        EventId = 6670,
        Level = LogLevel.Warning,
        Message = "Dars yakunida xona yopilmadi: dars={SessionId}, xona={Room}")]
    internal static partial void RoomCloseFailed(ILogger logger, Exception exception, long sessionId, string room);

    [LoggerMessage(
        EventId = 6671,
        Level = LogLevel.Warning,
        Message = "Dars yakunida LiveKit xonani yopishni rad etdi: dars={SessionId}, xona={Room}: {Error}")]
    internal static partial void RoomCloseRejected(ILogger logger, long sessionId, string room, string error);

    [LoggerMessage(
        EventId = 6672,
        Level = LogLevel.Information,
        Message = "O'quvchi darsdan chiqarildi: dars={SessionId}, o'quvchi={StudentId}, kim={ActorId}")]
    internal static partial void ParticipantRemoved(ILogger logger, long sessionId, long studentId, long actorId);
}
