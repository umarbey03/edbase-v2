using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Zinnur.Application.Common.Models;
using Zinnur.Application.LiveSessions.Dtos;
using Zinnur.Application.LiveSessions.Services;
using Zinnur.Domain.Enums;

namespace Zinnur.WebApi.Controllers;

/// <summary>Jonli darslar: ro'yxat, boshlash/yakunlash, LiveKit tokeni va davomat.</summary>
[ApiController]
[Route("api/v1/live-sessions")]
[Authorize]
[Produces("application/json")]
public sealed class LiveSessionsController(
    ILiveSessionService sessions,
    IAttendanceService attendance,
    ILessonGradeService grades) : ControllerBase
{
    /// <summary>Foydalanuvchining yaqin darslari (roli bo'yicha filtrlanadi).</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<LiveSessionDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<LiveSessionDto>>> List(CancellationToken ct) =>
        Ok(await sessions.ListForUserAsync(CurrentUserId, ct));

    /// <summary>
    /// KALENDAR: sana oralig'idagi darslar (bekor qilinganlari ham) va
    /// o'quvchining har darsdagi davomati.
    ///
    /// ★ Yuqoridagi <c>GET /live-sessions</c> shartnomasi O'ZGARMADI —
    /// u "yaqin darslar" uchun qoladi. Kalendar boshqa savolga javob
    /// beradi, shuning uchun alohida yo'l va alohida DTO.
    ///
    /// Marshrut <c>{id:long}</c> bilan to'qnashmaydi: "calendar" son emas.
    /// </summary>
    /// <param name="from">Mahalliy sana <c>YYYY-MM-DD</c>, KIRADI.</param>
    /// <param name="to">Mahalliy sana, KIRADI. Oraliq 92 kundan oshmasin.</param>
    [HttpGet("calendar")]
    [ProducesResponseType<IReadOnlyList<CalendarSessionDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<CalendarSessionDto>>> Calendar(
        [FromQuery] DateOnly from, [FromQuery] DateOnly to, CancellationToken ct) =>
        Ok(await sessions.GetCalendarAsync(CurrentUserId, from, to, ct));

    /// <summary>
    /// DARSLAR JADVALI (R31): xodimning darslari + har biriga o'quvchilar
    /// soni, qatnashganlar soni va davomiylik.
    ///
    /// ★ Yuqoridagi ikkala shartnoma ham O'ZGARMADI — bu UCHINCHI yo'l va
    /// uchinchi DTO. Sabab <see cref="SessionStatsDto"/> izohida (qisqasi:
    /// <c>GET /live-sessions</c> ni frontend allaqachon ishlatadi).
    ///
    /// Marshrut <c>{id:long}</c> bilan to'qnashmaydi: "stats" son emas.
    ///
    /// 🔴 <c>Student</c> ATAYLAB YO'Q: sanoqlar guruhdagi BOSHQA o'quvchilar
    /// haqidagi ma'lumot. O'quvchi o'z davomatini kalendardan ko'radi.
    /// Atribut faqat DARVOZA — "aynan MENING darslarim" filtri servis
    /// ichida (<c>ScopeByRole</c>).
    /// </summary>
    /// <param name="status">Holat filtri: <c>Scheduled|Live|Ended|Cancelled</c>.</param>
    /// <param name="groupId">Bitta guruh kesimi (ixtiyoriy).</param>
    [HttpGet("stats")]
    [Authorize(Roles = AttendanceRoles)]
    [ProducesResponseType<PagedResult<SessionStatsDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResult<SessionStatsDto>>> Stats(
        [FromQuery] SessionStatus? status,
        [FromQuery] long? groupId,
        [FromQuery] int page,
        [FromQuery] int pageSize,
        CancellationToken ct) =>
        Ok(await sessions.GetStatsAsync(
            new SessionStatsQuery(
                status,
                groupId,

                // Bo'sh so'rov parametri `0` bo'lib keladi; servis
                // `Math.Max`/`Math.Clamp` bilan tuzatadi, lekin standart
                // qiymat SHU YERDA ham ko'rinib tursin — Swagger'ni o'qigan
                // odam "0 sahifa" degan ma'nosiz holatni o'ylamasin.
                page <= 0 ? 1 : page,
                pageSize <= 0 ? DefaultStatsPageSize : pageSize),
            CurrentUserId,
            ct));

    [HttpGet("{id:long}")]
    [ProducesResponseType<LiveSessionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<LiveSessionDto>> Get(long id, CancellationToken ct) =>
        Ok(await sessions.GetAsync(id, CurrentUserId, ct));

    /// <summary>Darsni boshlash (faqat host).</summary>
    [HttpPost("{id:long}/start")]
    [Authorize(Roles = "Teacher,Assistant,Methodist,Academic,Admin")]
    [ProducesResponseType<LiveSessionDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<LiveSessionDto>> Start(long id, CancellationToken ct) =>
        Ok(await sessions.StartAsync(id, CurrentUserId, ct));

    /// <summary>Darsni yakunlash (faqat host). Davomat ham yakunlanadi.</summary>
    [HttpPost("{id:long}/end")]
    [Authorize(Roles = "Teacher,Assistant,Methodist,Academic,Admin")]
    [ProducesResponseType<LiveSessionDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<LiveSessionDto>> End(long id, CancellationToken ct) =>
        Ok(await sessions.EndAsync(id, CurrentUserId, ct));

    /// <summary>Tasodifan yakunlangan darsni qayta ochish (faqat host, 5 daqiqa ichida).</summary>
    [HttpPost("{id:long}/reopen")]
    [Authorize(Roles = "Teacher,Assistant,Methodist,Academic,Admin")]
    [ProducesResponseType<LiveSessionDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<LiveSessionDto>> Reopen(long id, CancellationToken ct) =>
        Ok(await sessions.ReopenAsync(id, CurrentUserId, ct));

    /// <summary>
    /// Darsni qo'lda bekor qilish (bayram, ustoz kasal va h.k.).
    ///
    /// ⚠️ FAQAT ACADEMIC/ADMIN — atribut DARVOZA, haqiqiy tekshiruv
    /// <c>LiveSessionService.CancelAsync</c> ichida (loyiha egasi:
    /// "buni qo'lda o'quv va admin bo'limi orqali qilinishi kerak bo'ladi").
    /// Guruh jadvali avtomatik qayta tuziladi — o'rnini bosuvchi dars
    /// oxiriga qo'shiladi.
    /// </summary>
    [HttpPost("{id:long}/cancel")]
    [Authorize(Roles = "Academic,Admin")]
    [ProducesResponseType<LiveSessionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<LiveSessionDto>> Cancel(
        long id, [FromBody] CancelSessionRequest? request, CancellationToken ct) =>
        Ok(await sessions.CancelAsync(id, request?.Reason, CurrentUserId, ct));

    /// <summary>
    /// Darsni "bepul" deb belgilash/bekor qilish (2026-08-16).
    ///
    /// ⚠️ FAQAT ACADEMIC/ADMIN — `Cancel` bilan AYNI mulohaza. Dars
    /// allaqachon yakunlangan (va hisoblangan) bo'lsa ham ishlaydi: avval
    /// yechilgan summa HAQIQATDA orqaga qaytariladi (izoh: <c>LiveSessionService.
    /// SetFreeLessonAsync</c>).
    /// </summary>
    [HttpPut("{id:long}/free-lesson")]
    [Authorize(Roles = "Academic,Admin")]
    [ProducesResponseType<FreeLessonStatusDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<FreeLessonStatusDto>> SetFreeLesson(
        long id, [FromBody] SetFreeLessonRequest request, CancellationToken ct) =>
        Ok(await sessions.SetFreeLessonAsync(id, request, CurrentUserId, ct));

    /// <summary>
    /// LiveKit'ga ulanish uchun token.
    /// Ruxsat (a'zolik/host) va dars holati servis ichida tekshiriladi.
    /// </summary>
    [HttpPost("{id:long}/token")]
    [ProducesResponseType<LiveKitJoinDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<LiveKitJoinDto>> CreateToken(long id, CancellationToken ct) =>
        Ok(await sessions.CreateJoinTokenAsync(id, CurrentUserId, ct));

    /// <summary>
    /// Ishtirokchining mikrofonini yoki kamerasini O'CHIRISH (2026-09-09) —
    /// Telegram guruh qo'ng'irog'idagi "mute" kabi. Faqat o'chirish:
    /// yoqishni o'quvchining o'zi qiladi.
    ///
    /// Atributdagi rollar DARVOZA; "aynan shu darsning hosti" tekshiruvi
    /// servis ichida. LiveKit rad etsa (o'quvchi xonadan chiqib ketgan) — 409.
    /// </summary>
    [HttpPost("{id:long}/participants/{userId:long}/mute")]
    [Authorize(Roles = "Teacher,Assistant,Methodist,Academic,Admin")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> MuteParticipant(
        long id, long userId, [FromBody] MuteParticipantRequest request, CancellationToken ct)
    {
        await sessions.MuteParticipantAsync(id, userId, request.Source, CurrentUserId, ct);
        return NoContent();
    }

    /// <summary>
    /// O'quvchini jonli darsdan CHIQARISH (2026-10-31). Faqat host, faqat
    /// o'quvchini; shu dars davomida qayta token berilmaydi. Ruxsat va
    /// "aynan shu dars" tekshiruvi servis ichida (mute bilan AYNI).
    /// </summary>
    [HttpPost("{id:long}/participants/{userId:long}/remove")]
    [Authorize(Roles = "Teacher,Assistant,Methodist,Academic,Admin")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RemoveParticipant(long id, long userId, CancellationToken ct)
    {
        await sessions.RemoveParticipantAsync(id, userId, CurrentUserId, ct);
        return NoContent();
    }

    /// <summary>
    /// KLIENT DIAGNOSTIKASI (2026-09-14): brauzer jonli darsdagi ulanish
    /// hodisalarini paket qilib yuboradi, har hodisa bitta strukturali LOG
    /// qatori bo'ladi. Bazaga YOZILMAYDI. Nima uchun kerakligi —
    /// <see cref="LiveSessionClientEventsRequest"/> izohida.
    ///
    /// Rol atributi YO'Q — har qanday rol. "Aynan shu darsga ruxsati bor"
    /// tekshiruvi servis ichida (token bilan AYNI), dars holati va
    /// qarzdorlik esa ATAYLAB tekshirilmaydi (sabab servisda).
    ///
    /// ★ TEZLIK CHEGARASI (<c>EnableRateLimiting</c>) YO'Q: mavjud
    ///   siyosatlarning hammasi IP bo'yicha, bitta maktab esa bitta NAT
    ///   ortida — butun sinf bitta budjetni bo'lishib, diagnostika aynan
    ///   ko'p uzilish bo'lgan darsda yo'qolardi. Buning o'rniga: paketda
    ///   ko'pi bilan 50 hodisa va <see cref="MaxClientEventsRequestBytes"/>.
    ///
    /// ⚠️ <c>navigator.sendBeacon</c> BILAN ISHLAMAYDI — u
    ///    <c>Authorization</c> sarlavhasini yubora olmaydi (401).
    ///    Sahifa yopilayotganda <c>fetch(..., { keepalive: true })</c>.
    /// </summary>
    /// <response code="400">Hodisa 0 ta yoki 50 tadan ko'p, yoki hodisada <c>type</c>/<c>at</c> yo'q.</response>
    /// <response code="403">Foydalanuvchi bu darsning guruhida emas.</response>
    /// <response code="404">Dars yo'q.</response>
    [HttpPost("{id:long}/client-events")]
    [RequestSizeLimit(MaxClientEventsRequestBytes)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ClientEvents(
        long id, [FromBody] LiveSessionClientEventsRequest request, CancellationToken ct)
    {
        await sessions.RecordClientEventsAsync(id, request, CurrentUserId, ct);
        return NoContent();
    }

    // ================================================================= DAVOMAT

    /// <summary>
    /// Dars bo'yicha DAVOMAT VARAG'I: guruhning har bir o'quvchisi bitta
    /// qator. Yozuvi yo'q o'quvchi ham qaytadi (<c>status: null</c>) —
    /// aks holda uni belgilashning umuman yo'li bo'lmasdi.
    ///
    /// RUXSAT: o'quv bo'limi/admin, guruh ustozi/kuratori, bog'langan
    /// kurator guruhi xodimi, darsning hosti. O'QUVCHI — 403.
    ///
    /// Atributdagi rollar faqat DARVOZA; "aynan SHU guruh" tekshiruvi
    /// servis ichida (ustoz begona guruh darsini so'rasa 403).
    /// </summary>
    [HttpGet("{id:long}/attendance")]
    [Authorize(Roles = AttendanceRoles)]
    [ProducesResponseType<SessionAttendanceDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SessionAttendanceDto>> Attendance(
        long id, CancellationToken ct) =>
        Ok(await attendance.GetSessionAttendanceAsync(id, CurrentUserId, ct));

    /// <summary>
    /// Bitta o'quvchining shu darsdagi davomatini QO'LDA tuzatadi.
    ///
    /// ★ PUT — TO'LIQ ALMASHTIRISH: <c>reason</c> yuborilmasa avvalgi
    /// sabab O'CHADI. Qator hali bo'lmasa YARATILADI.
    ///
    /// Vaqt o'lchovlari (kirish/chiqish/davomiylik) O'ZGARMAYDI — ular
    /// o'lchov, baho emas. Tuzatilgan qator dars yakunlanganda qayta
    /// hisoblanmaydi (<c>isManual = true</c>).
    ///
    /// Har chaqiruv AUDIT izi qoldiradi (kim, qachon, nimadan-nimaga).
    /// </summary>
    /// <response code="400">Holat berilmagan/noma'lum yoki sabab 300 belgidan uzun.</response>
    /// <response code="404">Dars yo'q yoki o'quvchi bu darsning guruhiga tegishli emas.</response>
    /// <response code="409">Dars bekor qilingan yoki qator bir vaqtda ikki joydan o'zgardi.</response>
    [HttpPut("{id:long}/attendance/{studentId:long}")]
    [Authorize(Roles = AttendanceRoles)]
    [ProducesResponseType<AttendanceRowDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AttendanceRowDto>> UpdateAttendance(
        long id,
        long studentId,
        [FromBody] UpdateAttendanceRequest request,
        CancellationToken ct) =>
        Ok(await attendance.UpdateAsync(id, studentId, request, CurrentUserId, ct));

    /// <summary>
    /// "Sababli" deb belgilaydi (2026-08-16) — o'quvchi darsga sababli
    /// kelolmagan bo'lsa, shu dars uchun to'lov yechib olinmasin.
    ///
    /// ⚠️ FAQAT ACADEMIC/ADMIN — davomat holatini tuzatishdan (yuqoridagi
    /// endpoint, kengroq ro'yxat) FARQLI, atribut BU YO'LDA TORROQ.
    /// Haqiqiy tekshiruv baribir <c>AttendanceService.SetExcusedAsync</c>
    /// ichida (loyiha egasi: "qo'lda o'quv va admin bo'limi orqali").
    /// </summary>
    /// <response code="404">Dars yo'q yoki o'quvchi bu darsning guruhiga tegishli emas.</response>
    /// <response code="409">Dars bekor qilingan.</response>
    [HttpPut("{id:long}/attendance/{studentId:long}/excuse")]
    [Authorize(Roles = "Academic,Admin")]
    [ProducesResponseType<AttendanceRowDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AttendanceRowDto>> SetExcused(
        long id,
        long studentId,
        [FromBody] SetExcusedRequest request,
        CancellationToken ct) =>
        Ok(await attendance.SetExcusedAsync(id, studentId, request, CurrentUserId, ct));

    /* ═══════════════════════════════════════════════════════════════════
       R24 · DARS BAHOSI — "baholar har bitta darsga qo'yiladi"

       ★ MARSHRUT DAVOMATNIKI BILAN AYNI SHAKLDA (`/{id}/grades`,
       `/{id}/grades/{studentId}`): ustoz paneli ikkala matritsani ham
       BIR XIL naqsh bilan yig'adi (ustunlar oynasi -> har dars uchun
       bitta varaq).

       ⚠️ `/api/v1/assignments/{id}/submissions` BILAN ARALASHTIRILMAYDI —
       u VAZIFA bahosi (topshirilgan ishning bahosi), bu esa DARS bahosi.
       Farqi `LessonGrade` sinfi izohida.
       ═══════════════════════════════════════════════════════════════════ */

    /// <summary>
    /// Dars bo'yicha BAHO VARAG'I: guruhning har bir o'quvchisi bitta qator.
    /// Bahosi yo'q o'quvchi ham qaytadi (<c>score: null</c>).
    ///
    /// RUXSAT: davomat varag'i BILAN AYNI — o'quv bo'limi/admin, guruh
    /// ustozi/kuratori, bog'langan kurator guruhi xodimi, darsning hosti.
    /// O'QUVCHI — 403.
    /// </summary>
    [HttpGet("{id:long}/grades")]
    [Authorize(Roles = AttendanceRoles)]
    [ProducesResponseType<SessionLessonGradesDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SessionLessonGradesDto>> Grades(
        long id, CancellationToken ct) =>
        Ok(await grades.GetSessionGradesAsync(id, CurrentUserId, ct));

    /// <summary>
    /// Bitta o'quvchining shu darsdagi bahosini qo'yadi yoki qayta yozadi.
    ///
    /// ★ PUT — TO'LIQ ALMASHTIRISH: <c>comment</c> yuborilmasa avvalgi izoh
    /// O'CHADI. Qator hali bo'lmasa YARATILADI (upsert).
    ///
    /// <c>maxScore</c> yuborilmasa standart shkala ishlatiladi (javobdagi
    /// <c>defaultMaxScore</c>). Har chaqiruv AUDIT izi qoldiradi.
    /// </summary>
    /// <response code="400">Ball berilmagan, manfiy, maxrajdan katta yoki izoh 500 belgidan uzun.</response>
    /// <response code="404">Dars yo'q yoki o'quvchi bu darsning guruhiga tegishli emas.</response>
    /// <response code="409">Dars BEKOR QILINGAN yoki qator bir vaqtda ikki joydan o'zgardi.</response>
    [HttpPut("{id:long}/grades/{studentId:long}")]
    [Authorize(Roles = AttendanceRoles)]
    [ProducesResponseType<LessonGradeRowDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<LessonGradeRowDto>> UpsertGrade(
        long id,
        long studentId,
        [FromBody] UpsertLessonGradeRequest request,
        CancellationToken ct) =>
        Ok(await grades.UpsertAsync(id, studentId, request, CurrentUserId, ct));

    /// <summary>
    /// Bahoni butunlay OLIB TASHLAYDI.
    ///
    /// ★ "0 QO'YISH" BILAN ARALASHTIRILMAYDI: 0 — reytingga to'liq
    /// kiradigan haqiqiy baho, o'chirilgan baho esa umuman hisobga
    /// olinmaydi. Bu yo'lsiz adashib qo'yilgan bahoni tuzatishning yagona
    /// usuli o'quvchiga 0 yozib qo'yish bo'lardi.
    ///
    /// IDEMPOTENT: bahosi yo'q katak uchun ham 204.
    /// </summary>
    [HttpDelete("{id:long}/grades/{studentId:long}")]
    [Authorize(Roles = AttendanceRoles)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteGrade(
        long id, long studentId, CancellationToken ct)
    {
        await grades.DeleteAsync(id, studentId, CurrentUserId, ct);
        return NoContent();
    }

    /// <summary>Chatning oxirgi xabarlari (sahifa ochilganda bir marta yuklanadi).</summary>
    [HttpGet("{id:long}/messages")]
    [ProducesResponseType<IReadOnlyList<ChatMessageDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ChatMessageDto>>> Messages(
        long id, [FromQuery] int take = 50, CancellationToken ct = default) =>
        Ok(await sessions.GetRecentMessagesAsync(id, CurrentUserId, take, ct));

    private long CurrentUserId =>
        long.Parse(
            User.FindFirstValue(ClaimTypes.NameIdentifier)!,
            CultureInfo.InvariantCulture);

    /// <summary>
    /// Dars varaqlariga (DAVOMAT va R24 dagi BAHO) umuman kira oladigan
    /// rollar (DARVOZA).
    ///
    /// ★ IKKALA VARAQ UCHUN BITTA DOIMIY — ataylab: ular bir ekranning
    /// ikki tabi va ro'yxatlar ayrilsa ustoz bir tabni ko'rib
    /// ikkinchisida 403 olardi. Nom tarixiy sabab bilan "Attendance"
    /// bo'lib qoldi.
    ///
    /// ★ `Student` ATAYLAB YO'Q: o'quvchi o'z davomatini o'zgartira olsa,
    /// davomat foizi, reyting va ogohlantirishlar ma'nosini yo'qotardi.
    /// U o'z davomatini `GET /api/v1/progress/attendance` va kalendar
    /// orqali FAQAT KO'RADI.
    /// </summary>
    private const string AttendanceRoles = "Teacher,Assistant,Methodist,Academic,Admin";

    /// <summary>
    /// Darslar jadvalining standart sahifa hajmi — frontend jadvali bilan
    /// AYNI (<c>TeacherSessionsTable.vue</c>).
    /// </summary>
    private const int DefaultStatsPageSize = 20;

    /// <summary>
    /// Diagnostika paketining QAT'IY hajm chegarasi (256 KB).
    ///
    /// ★ NIMA UCHUN KERAK: satrlar servisda qirqiladi, lekin faqat JSON
    ///   to'liq o'qilgandan KEYIN. Chegarasiz (Kestrel standarti 30 MB)
    ///   bitta so'rov serverga ulkan satrni xotiraga yuklatishi mumkin edi.
    ///
    /// Qiymat HAQIQIY paketdan ~10 barobar katta (50 hodisa × ~500 bayt):
    /// chegara klientning uzun xato matni tufayli emas, faqat suiiste'molda
    /// ishga tushsin.
    /// </summary>
    private const long MaxClientEventsRequestBytes = 256 * 1024;
}
