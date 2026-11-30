using Zinnur.Domain.Common;
using Zinnur.Domain.Enums;

namespace Zinnur.Domain.Entities;

/// <summary>
/// O'quvchining bitta jonli darsdagi davomati.
/// (SessionId, StudentId) — UNIKAL.
/// </summary>
public class Attendance : BaseEntity
{
    /// <summary>Shu vaqtdan kam qatnashgan "Partial" hisoblanadi.</summary>
    public const int MinFullAttendanceSeconds = 15 * 60;

    public long SessionId { get; set; }

    public LiveSession? Session { get; set; }

    public long StudentId { get; set; }

    public User? Student { get; set; }

    public AttendanceStatus Status { get; set; } = AttendanceStatus.Absent;

    /// <summary>BIRINCHI kirish — tarix uchun, hech qachon o'zgarmaydi.</summary>
    public DateTimeOffset? FirstJoinAt { get; set; }

    /// <summary>
    /// OXIRGI kirish — har ulanishda yangilanadi. Davomiylik SHUNDAN hisoblanadi.
    ///
    /// NIMA UCHUN IKKITA MAYDON: eski tizimda faqat bitta `joined_at` bor edi va
    /// u faqat birinchi kirishda yozilardi, chiqishda esa
    /// `duration += now - joined_at` qilinardi. Natijada zaif internetda
    /// qayta ulangan o'quvchining vaqti har safar dars boshidan qayta
    /// qo'shilardi: 80 daqiqalik darsda 125 daqiqa chiqishi mumkin edi.
    /// </summary>
    public DateTimeOffset? LastJoinAt { get; set; }

    public DateTimeOffset? LeftAt { get; set; }

    /// <summary>Faqat YAKUNLANGAN seanslar yig'indisi.</summary>
    public int DurationSeconds { get; set; }

    /// <summary>Qo'lda o'zgartirilganmi (ustoz/o'quv bo'limi).</summary>
    public bool IsManual { get; set; }

    /// <summary>
    /// Kirish-chiqish oraliqlari (2026-11-30): darsning QAYSI qismida
    /// bo'lgani. <see cref="DurationSeconds"/> faqat jami vaqtni aytardi.
    /// Bazada <c>jsonb</c>.
    /// </summary>
    public List<AttendanceSegment> Segments { get; set; } = [];

    /// <summary>Qisqa uzilish (qayta ulanish) alohida oraliq bo'lib ko'rinmasin.</summary>
    public static readonly TimeSpan SegmentMergeGap = TimeSpan.FromSeconds(45);

    /// <summary>Ulanishi tinimsiz uziladigan qurilma qatorni cheksiz kattalashtirmasin.</summary>
    public const int MaxSegments = 60;

    /// <summary>
    /// Qo'lda tuzatish SABABI — "interneti uzildi", "kasal", "kechikib
    /// keldi". Faqat <see cref="IsManual"/> bo'lganda ma'noli.
    ///
    /// NIMA UCHUN AUDITDA EMAS, SHU YERDA HAM: bu joriy holatning
    /// TUSHUNTIRISHI va davomat jadvalidagi katakda ko'rsatiladi. Audit
    /// esa TARIX — undan "hozirgi sabab nima" degan savolga javob olish
    /// har katak uchun alohida so'rov talab qilardi (jadvalda 30 o'quvchi
    /// × 70 dars).
    /// </summary>
    public string? Reason { get; set; }

    /// <summary>
    /// ★ "SABABLI" BELGISI (2026-08-16) — FAQAT Academic/Admin qo'yadi
    /// (`AttendanceService.SetExcusedAsync`). Talab: *"agarki o'quvchi
    /// darsga sababli kira olmagan bo'lsa bu dars uchun to'lov yechib
    /// olinmasligi kerak"* — bosqichma-bosqich to'lov hisoblash
    /// (`LessonAccrualService`) shu bayroqni tekshiradi.
    ///
    /// ★ NEGA MUSTAQIL BAYROQ, YANGI <see cref="AttendanceStatus"/>
    /// QIYMATI EMAS: "sabablimi" savoli "nima bo'ldi" savolidan MUSTAQIL —
    /// odatda <c>Absent</c>+sababli bo'ladi, lekin nazariy jihatdan
    /// oldindan sababli deb belgilangan o'quvchi baribir kelib qolishi
    /// mumkin (<c>Present</c>+sababli). 4 qiymatli <see cref="Status"/>
    /// bunday kombinatsiyani ifodalay olmasdi.
    ///
    /// ★ <see cref="IsManual"/> BAYROG'INI TALAB QILMAYDI VA UNGA
    /// TEGMAYDI: <c>IsManual</c> faqat <see cref="Status"/> avtomatik
    /// qayta hisoblanishini to'sadi (`RegisterJoin`/`Finalize`). Bu
    /// maydonni esa o'sha metodlar UMUMAN o'qimaydi/yozmaydi — ya'ni
    /// "o'quvchi kutilmaganda kelib qolsa `IsExcused` buzilmasligi kerak"
    /// talabi ALOHIDA himoyasiz, QURILISH orqali bajariladi.
    /// </summary>
    public bool IsExcused { get; set; }

    /// <summary>
    /// Sababli deb belgilash izohi — <see cref="Reason"/>dan ATAYLAB
    /// ALOHIDA (u <see cref="IsManual"/> bilan bog'liq, holat tuzatish
    /// izohi). Faqat <see cref="IsExcused"/> bo'lganda ma'noli.
    /// </summary>
    public string? ExcuseReason { get; set; }

    // ---------------------------------------------------------------- xatti-harakat

    /// <summary>
    /// Sababli/sababsiz deb belgilaydi (yoki bekor qiladi). Bir marta
    /// qo'yilgan bayroq AVTOMATIK qaytarilmaydi — xodim o'zi qo'lda
    /// o'chiradi (<see cref="IsManual"/>ning "qo'lda qaror — qat'iy"
    /// falsafasi bilan AYNI).
    /// </summary>
    public void MarkExcused(bool excused, string? reason, DateTimeOffset now)
    {
        IsExcused = excused;
        ExcuseReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        UpdatedAt = now;
    }

    /// <summary>
    /// ★ QO'LDA TUZATISH (ustoz / kurator / o'quv bo'limi).
    ///
    /// FAQAT bahoni va sababni o'zgartiradi. Vaqt maydonlariga
    /// (<see cref="FirstJoinAt"/>, <see cref="LastJoinAt"/>,
    /// <see cref="LeftAt"/>, <see cref="DurationSeconds"/>) UMUMAN
    /// TEGMAYDI.
    ///
    /// NIMA UCHUN TEGMAYDI: bu maydonlar SignalR hodisalarining o'lchov
    /// natijasi va <see cref="RegisterJoin"/>/<see cref="RegisterLeave"/>
    /// juftligi ular ustida invariant saqlaydi ("qayta ulanish vaqtni ikki
    /// barobar qilmaydi"). Qo'lda tuzatish ular ichiga yozsa, o'quvchi
    /// hozir XONADA bo'lgan holatda ochiq seans buzilib, dars oxiridagi
    /// <see cref="Finalize"/> vaqtni noto'g'ri qo'shardi. Ustoz "kelgan"
    /// deb belgilaydi — o'lchov esa o'zi bo'lganicha qoladi va
    /// <see cref="IsManual"/> bayrog'i "bu son emas, QAROR" deb aytadi.
    ///
    /// Shu tufayli tuzatishni dars DAVOM ETAYOTGANDA ham qilish xavfsiz:
    /// keyingi <see cref="RegisterJoin"/> ham, yakuniy
    /// <see cref="Finalize"/> ham <see cref="IsManual"/> tufayli bahoni
    /// qayta yozmaydi.
    /// </summary>
    /// <param name="status">Yangi baho.</param>
    /// <param name="reason">Sabab (ixtiyoriy). <c>null</c> — sabab tozalanadi.</param>
    /// <param name="now">Amal vaqti (UTC).</param>
    public void ApplyManual(AttendanceStatus status, string? reason, DateTimeOffset now)
    {
        Status = status;
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        IsManual = true;
        UpdatedAt = now;
    }

    /// <summary>O'quvchi xonaga kirdi (birinchi marta yoki qayta ulandi).</summary>
    public void RegisterJoin(DateTimeOffset now)
    {
        // ★ OCHIQ SEANS AVVAL YOPILADI (2026-10-22): qayta ulanish yoki
        // ikkinchi tab `RegisterLeave`siz keladi (eski ulanish keyinroq,
        // ~30-45 s da uziladi). Ilgari `LastJoinAt` shunchaki qayta
        // yozilar va o'tgan daqiqalar JIMGINA yo'qolardi.
        if (LastJoinAt is { } open && now > open)
            DurationSeconds += (int)(now - open).TotalSeconds;

        OpenSegment(now);

        FirstJoinAt ??= now;      // tarix — o'zgarmaydi
        LastJoinAt = now;         // joriy seans boshlanishi
        LeftAt = null;
        UpdatedAt = now;

        // QO'LDA QO'YILGAN BAHOGA TEGILMAYDI.
        //
        // Sabab: ilgari bu shart yo'q edi va assimetriya tuzoq hosil qilardi —
        // ustoz o'quvchini qo'lda "Absent" deb belgilaydi (IsManual=true), keyin
        // o'quvchi qayta ulanadi va status jimgina "Present" ga o'zgaradi.
        // `Finalize()` esa AYNAN IsManual tufayli qayta hisoblamaydi, natijada
        // noto'g'ri "Present" abadiy qolib ketardi — `IsManual` bayrog'i aynan
        // shundan himoya qilish uchun mavjud.
        if (IsManual) return;

        if (Status == AttendanceStatus.Absent)
            Status = AttendanceStatus.Present;
    }

    /// <summary>O'quvchi xonadan chiqdi — SHU seans vaqti qo'shiladi.</summary>
    public void RegisterLeave(DateTimeOffset now)
    {
        if (LastJoinAt is { } joined && now > joined)
            DurationSeconds += (int)(now - joined).TotalSeconds;

        CloseSegment(now);

        LastJoinAt = null;        // seans yopildi — ikki marta qo'shilmaydi
        LeftAt = now;
        UpdatedAt = now;
    }

    /// <summary>Dars yakunlanganda: ochiq seansni yopadi va yakuniy holatni qo'yadi.</summary>
    public void Finalize(DateTimeOffset now)
    {
        if (LastJoinAt is not null)
            RegisterLeave(now);   // xonadan chiqmasdan dars tugagan

        if (IsManual) return;     // qo'lda qo'yilgan bahoga tegmaymiz

        Status = DurationSeconds switch
        {
            0 => AttendanceStatus.Absent,
            < MinFullAttendanceSeconds => AttendanceStatus.Partial,
            _ => AttendanceStatus.Present,
        };

        UpdatedAt = now;
    }

    private void OpenSegment(DateTimeOffset now)
    {
        if (Segments.Count > 0)
        {
            var last = Segments[^1];

            // Ochiq oraliq bor (ikkinchi tab / uzilish xabarisiz qayta ulanish) —
            // odam xonadan chiqmagan, oraliq davom etadi.
            if (last.LeftAt is null) return;

            // Qisqa uzilish — o'sha oraliqning davomi.
            if (now - last.LeftAt.Value <= SegmentMergeGap || Segments.Count >= MaxSegments)
            {
                Segments[^1] = last with { LeftAt = null };
                Segments = [.. Segments];
                return;
            }
        }

        Segments = [.. Segments, new AttendanceSegment(now, null)];
    }

    private void CloseSegment(DateTimeOffset now)
    {
        if (Segments.Count == 0 || Segments[^1].LeftAt is not null) return;

        var last = Segments[^1];
        Segments[^1] = last with { LeftAt = now < last.JoinedAt ? last.JoinedAt : now };
        Segments = [.. Segments];
    }
}

/// <summary>Darsda bo'lingan bitta oraliq. <see cref="LeftAt"/> <c>null</c> — hozir xonada.</summary>
public sealed record AttendanceSegment(DateTimeOffset JoinedAt, DateTimeOffset? LeftAt);
