namespace Zinnur.Domain.Enums;

/// <summary>Foydalanuvchi roli. Bazada int sifatida saqlanadi.</summary>
/// <remarks>
/// Tartib MUHIM: qiymatlar bazaga yozilgan. Yangi rol FAQAT oxiriga qo'shiladi,
/// mavjud raqamlar hech qachon o'zgartirilmaydi.
/// </remarks>
public enum UserRole
{
    Student = 0,
    Teacher = 1,
    Assistant = 2,
    Academic = 3,
    Admin = 4,

    /// <summary>
    /// Metodist (2026-11-30): ustozlar va kuratorlarga "Ustozlar guruhi"
    /// orqali dars o'tadi, platformadagi darslarni kuzatadi, yozuvlarni
    /// ko'radi va dars tahlilini yozadi. Moliya va boshqaruvga kirmaydi.
    /// </summary>
    Methodist = 5,
}

/// <summary>Dars turi: ustoz darsi yoki yordamchi (kurator) darsi.</summary>
public enum SessionType
{
    Teacher = 0,
    Assistant = 1,
}

/// <summary>Jonli dars holati.</summary>
public enum SessionStatus
{
    Scheduled = 0,
    Live = 1,
    Ended = 2,
    Cancelled = 3,
}

/// <summary>Davomat holati.</summary>
public enum AttendanceStatus
{
    Absent = 0,
    Present = 1,
    Late = 2,
    Partial = 3,
}

/// <summary>Guruhdagi a'zolik holati.</summary>
public enum MemberStatus
{
    Active = 0,
    Paused = 1,
    Stopped = 2,
    Moved = 3,
}

/// <summary>Guruh turi — jadval qoidalari shunga bog'liq.</summary>
public enum GroupType
{
    /// <summary>Oddiy ustoz guruhi. Haftada ANIQ 2 kun dars.</summary>
    Group = 0,

    /// <summary>Yakka o'quvchi. Haftada 1..7 kun.</summary>
    Individual = 1,

    /// <summary>
    /// Kurator (yordamchi) guruhi. Haftada 1..7 kun (odatda 3).
    /// O'quvchilari BOG'LANGAN ustoz guruhlaridan keladi
    /// (<c>Group.CuratorGroupId</c>), o'zida to'g'ridan-to'g'ri a'zo bo'lmaydi.
    /// </summary>
    Curator = 2,

    /// <summary>
    /// Ustozlar guruhi (2026-11-30): metodist ustoz va kuratorlarga dars
    /// o'tadi. Tinglovchilar <c>StaffGroupMember</c> da turadi, o'quvchi
    /// a'zolar (<c>GroupMember</c>) BO'LMAYDI — shu tufayli to'lov, ball,
    /// oylik va o'quvchi hisobotlariga hech narsa tushmaydi.
    /// Haftada 1..7 kun.
    /// </summary>
    Staff = 3,
}

/// <summary>Uy vazifasiga topshirilgan javob holati.</summary>
public enum SubmissionStatus
{
    Submitted = 0,
    Graded = 1,
}

/// <summary>Test urinishi holati.</summary>
public enum AttemptStatus
{
    InProgress = 0,
    Submitted = 1,
}

/// <summary>Test turi: dars testi yoki umumiy musobaqa.</summary>
public enum TestKind
{
    /// <summary>Aniq bir kurs darsiga bog'langan (sur'at nazoratiga kiradi).</summary>
    Lesson = 0,

    /// <summary>Musobaqa testi — kursdan mustaqil, hammaga ochiq.</summary>
    Competition = 1,
}

/// <summary>Javob formati — o'quv bo'limi qaysi ko'rinishda javob qabul qilishini belgilaydi.</summary>
[Flags]
public enum AnswerFormats
{
    None = 0,
    Text = 1,
    Image = 2,
    Audio = 4,
}

/// <summary>Yuklangan fayl turi.</summary>
public enum AttachmentKind
{
    Image = 0,
    Audio = 1,
    Document = 2,
}

/// <summary>
/// Kurs darsining TURI.
/// </summary>
/// <remarks>
/// Tartib MUHIM: qiymatlar bazaga <c>int</c> sifatida yoziladi. Yangi qiymat
/// FAQAT oxiriga qo'shiladi.
///
/// ★ NIMA UCHUN BAYROQ (<c>bool IsExam</c>) EMAS: bugun ikki tur bor, lekin
/// "takrorlash", "loyiha ishi" kabi turlar qo'shilishi ehtimoli yuqori.
/// <c>bool</c> bo'lganda uchinchi tur ikkinchi <c>bool</c> ni talab qilardi
/// va (false,false)/(true,true) kabi MA'NOSIZ kombinatsiyalar paydo bo'lardi.
///
/// ★ TUR ASSET TURINI BELGILAYDI (<see cref="LessonAssetKind"/>):
/// <c>Normal</c> darsda faqat video, <c>Exam</c> darsda faqat rasm bo'ladi.
/// Invariant <see cref="Zinnur.Domain.Entities.ModuleLesson"/> da.
/// </remarks>
public enum LessonKind
{
    /// <summary>Odatiy video dars (bir yoki bir nechta video qism).</summary>
    Normal = 0,

    /// <summary>Imtihon darsi — video o'rniga rasm(lar) beriladi.</summary>
    Exam = 1,
}

/// <summary>
/// Darsga biriktirilgan media faylning turi.
/// </summary>
/// <remarks>
/// Tartib MUHIM: qiymatlar bazaga <c>int</c> sifatida yoziladi. Yangi qiymat
/// FAQAT oxiriga qo'shiladi.
///
/// ★ NIMA UCHUN <see cref="AttachmentKind"/> QAYTA ISHLATILMADI: u o'quvchi
/// YUBORADIGAN javob faylini tasvirlaydi (rasm/ovoz/hujjat) va unda
/// <c>Video</c> qiymati YO'Q — dars kontenti uchun esa video ASOSIY tur.
/// Mavjud enumga <c>Video</c> qo'shilsa, u o'quvchi javobida ham
/// "ruxsat etilgan" ko'rinib qolardi va har tekshiruv joyida qo'lda
/// istisno yozish kerak bo'lardi.
/// </remarks>
public enum LessonAssetKind
{
    /// <summary>Video qism (odatiy dars).</summary>
    Video = 0,

    /// <summary>Rasm (imtihon darsi topshiriqlari).</summary>
    Image = 1,
}

// ============================================================================
// MOLIYA (FAZA 4)
// ============================================================================

/// <summary>
/// Oylik to'lov yozuvining holati.
///
/// <c>Partial</c> ATAYLAB alohida: eski tizimda qisman to'lov ham "paid"
/// bo'lib qolardi va markaz jimgina pul yo'qotardi (100 000 so'm 540 000 lik
/// oyni yopardi).
/// </summary>
public enum PaymentStatus
{
    /// <summary>Yozuv ochilgan, hali to'lov tushmagan.</summary>
    Due = 0,

    /// <summary>Bir qismi to'langan — qolgani hamon qarz.</summary>
    Partial = 1,

    /// <summary>To'liq to'langan.</summary>
    Paid = 2,

    /// <summary>Kechirilgan (pul olinmagan, lekin qarz ham emas).</summary>
    Waived = 3,
}

/// <summary>Chegirma turi.</summary>
public enum DiscountKind
{
    /// <summary>Foizda (0..100).</summary>
    Percent = 0,

    /// <summary>Qat'iy summada (so'm).</summary>
    Amount = 1,
}

/// <summary>Moliya jurnalidagi yozuv turi.</summary>
public enum PaymentTransactionKind
{
    /// <summary>Naqd/karta orqali tushgan to'lov.</summary>
    Payment = 0,

    /// <summary>Qaytarilgan pul.</summary>
    Refund = 1,

    /// <summary>Kechirim (pul tushmagan).</summary>
    Waiver = 2,

    /// <summary>Balansdagi ortiqcha puldan yopilgan qarz.</summary>
    BalanceUse = 3,

    /// <summary>
    /// Allaqachon hisoblangan darsning yechilgan summasi bekor qilinib,
    /// balansga qaytarildi (dars keyinchalik bepul/sababli deb belgilandi).
    /// <see cref="Refund"/> DAN FARQ QILADI: bu yerda kassaga pul TUSHMAGAN
    /// va HALI ham tushmaydi — bu shunchaki "billing" tuzatishi.
    /// </summary>
    LessonReversal = 4,

    /*
      ══════════════════════════════════════════════════════════════════
       MUSTAQIL O'QISH OBUNASI PULI (2026-10-29, loyiha egasi qarori Q-5)
      ══════════════════════════════════════════════════════════════════
      ★ NEGA ALOHIDA TURLAR: obuna puli ilgari jurnalga UMUMAN yozilmasdi
        (faqat `SubscriptionPeriod.Amount`). Uni `Payment`/`Refund` bilan
        yozsak, guruh oylik to'lovlari hisobotiga (`PaymentSummary`) aralashib
        ketardi: "guruhlardan tushum" ko'payib, qarz yopilgandek ko'rinardi.
        Endi har so'm jurnalga kiradi va chiqadi, lekin O'Z turida.
      ⚠️ Tartib MUHIM — bazaga int sifatida yoziladi.
    */

    /// <summary>Mustaqil o'qish obunasi uchun kassaga tushgan pul (Payme/Click, naqd, karta).</summary>
    Subscription = 5,

    /// <summary>Obuna puli NAQD qaytarildi — kassadan chiqdi.</summary>
    SubscriptionRefund = 6,

    /// <summary>
    /// Obunaning ishlatilmagan qismi o'quvchi BALANSIGA o'tkazildi (tarif
    /// almashtirish, guruhga o'tish, bekor qilish). Kassaga pul tushmagan
    /// va chiqmagan — markaz qarzi obunadan balansga ko'chdi.
    /// </summary>
    SubscriptionCredit = 7,

    /// <summary>Obuna o'quvchi BALANSIDAN to'landi — kassaga yangi pul tushmagan.</summary>
    SubscriptionBalanceUse = 8,
}

/// <summary>
/// Obunani bekor qilganda pul bilan nima qilinadi (2026-10-29, Q-5).
/// Tartib MUHIM — bazaga emas, lekin API shartnomasiga kiradi.
/// </summary>
public enum SubscriptionRefundMode
{
    /// <summary>Pul qaytarilmaydi (masalan, qoida buzilgani uchun bekor qilindi).</summary>
    None = 0,

    /// <summary>Summa o'quvchi balansiga o'tkaziladi — keyin guruh yoki boshqa tarifga ishlatiladi.</summary>
    ToBalance = 1,

    /// <summary>Summa naqd qaytarildi — kassadan chiqdi.</summary>
    Cash = 2,
}

/// <summary>
/// Bir dars ulushi NEGA yechilmagani (2026-08-16). <c>LessonCharge.
/// SkipReason</c> da — <c>null</c> "to'liq yechilgan" degani.
/// </summary>
public enum LessonChargeSkipReason
{
    /// <summary>O'quvchi shu darsga individual "sababli" deb belgilangan.</summary>
    Excused = 0,

    /// <summary>Butun dars "bepul" deb belgilangan — barcha o'quvchiga baravar.</summary>
    Free = 1,
}

/// <summary>
/// Qarzdorlik uchun bloklash qamrovi. Ierarxik: keyingisi oldingisini
/// O'Z ICHIGA OLADI (<c>Platform</c> hamma narsani yopadi).
/// </summary>
public enum PaymentBlockScope
{
    /// <summary>Bloklash o'chiq.</summary>
    None = 0,

    /// <summary>Faqat video darslar (eng avval yopiladi).</summary>
    Video = 1,

    /// <summary>Video + jonli darsga kirish.</summary>
    Live = 2,

    /// <summary>Butun platforma.</summary>
    Platform = 3,
}

/// <summary>
/// To'lov usuli.
///
/// ATAYLAB IKKITA (qaror, 2026-07-30): markaz amalda faqat naqd va karta
/// qabul qiladi. Erkin satr bo'lganda `"naqd"`, `"cash"`, `"CASH"` uchalasi
/// ham yozilib, kunlik kassa hisoboti usul bo'yicha BO'LINMAY qolardi —
/// eski tizimda aynan shunday edi. Yangi usul qo'shilsa (Click, Payme) shu
/// yerga qo'shiladi va hisobot avtomatik ajratadi.
/// </summary>
public enum PaymentMethod
{
    Cash = 0,
    Card = 1,
}

/// <summary>
/// Oylik davri holati (2026-08-16, `PayrollApproval`) — Tutorbase/GetCourse
/// uslubidagi Draft → Approved → Paid oqimi. Tartib MUHIM (bazaga int
/// sifatida yoziladi).
/// </summary>
public enum PayrollApprovalStatus
{
    /// <summary>Hali ko'rib chiqilmagan — summa istalgan vaqt o'zgarishi mumkin.</summary>
    Draft = 0,

    /// <summary>Admin tasdiqladi — summa suratga olindi (`SnapshotTotalAmount`).</summary>
    Approved = 1,

    /// <summary>Xodimga to'landi — davr yopiq deb hisoblanadi.</summary>
    Paid = 2,
}

// ============================================================================
// USTOZ KUNLIK TASDIQLASH + O'RINBOSAR (2026-08-17)
// ============================================================================

/// <summary>
/// <see cref="Zinnur.Domain.Entities.TeacherDailyCheckin"/> ning bosqichi.
/// Tartib MUHIM (bazaga int sifatida yoziladi) — yangi qiymat FAQAT oxiriga.
/// </summary>
public enum TeacherCheckinStatus
{
    /// <summary>Savol yuborilgan, hali javob yo'q.</summary>
    Pending = 0,

    /// <summary>"Ha" — yakuniy holat.</summary>
    Confirmed = 1,

    /// <summary>"Yo'q" bosilgan — qaysi dars(lar) tanlanayapti.</summary>
    SelectingSessions = 2,

    /// <summary>Dars(lar) tanlandi — sabab matni kutilmoqda.</summary>
    AwaitingReason = 3,

    /// <summary>Sabab yozildi — necha kunga ekani kutilmoqda.</summary>
    AwaitingDays = 4,

    /// <summary>"Yo'q" — yakuniy holat, barcha ma'lumot to'liq.</summary>
    Declined = 5,
}

/// <summary>
/// <see cref="Zinnur.Domain.Entities.SessionCoverageRequest"/> holati.
/// Tartib MUHIM — yangi qiymat FAQAT oxiriga.
/// </summary>
public enum CoverageRequestStatus
{
    /// <summary>O'rinbosar hali topilmagan, takliflar yuborilgan/yuborilmoqda.</summary>
    Open = 0,

    /// <summary>O'rinbosar topildi (biror taklif qabul qilindi).</summary>
    Resolved = 1,

    /// <summary>Bekor qilindi (masalan dars o'zi bekor qilindi).</summary>
    Cancelled = 2,

    /// <summary>
    /// Nomzod rozi bo'ldi, lekin o'quv bo'limi hali TASDIQLAMAGAN (2026-10-22).
    /// Darsning ustozi (<c>HostId</c>) faqat tasdiqdan keyin almashadi.
    /// </summary>
    AwaitingApproval = 3,
}

// ============================================================================
// JARIMA (2026-08-18)
// ============================================================================

/// <summary>
/// Jarima NEGA yozilgani (<see cref="Zinnur.Domain.Entities.Penalty"/>).
/// Tartib MUHIM — yangi qiymat FAQAT oxiriga.
/// </summary>
public enum PenaltyKind
{
    /// <summary>Dars rejadagi vaqtdan kech boshlangan (avtomatik).</summary>
    LateStart = 0,

    /// <summary>Dars vaqti o'tgan, lekin umuman boshlanmagan (avtomatik).</summary>
    MissedLesson = 1,

    /// <summary>O'quv bo'limi qo'lda kiritgan.</summary>
    Manual = 2,
}

/// <summary>
/// Jarimaning holati.
///
/// ★ IKKI BOSQICH ATAYLAB (loyiha egasi qarori, 2026-08-18): avtomatik
/// aniqlangan jarima DARHOL oylikdan ushlanmaydi. Avval
/// <see cref="Pending"/> bo'lib turadi va administrator ko'rib chiqadi —
/// sabab uzrli bo'lishi mumkin (internet uzilgan, texnik nosozlik).
/// Faqat <see cref="Approved"/> bo'lgach oylikka manfiy tuzatma yoziladi.
/// </summary>
public enum PenaltyStatus
{
    /// <summary>Aniqlangan, lekin hali tasdiqlanmagan — oylikka TA'SIR QILMAYDI.</summary>
    Pending = 0,

    /// <summary>Tasdiqlangan — oylikdan ushlab qolinadi.</summary>
    Approved = 1,

    /// <summary>Bekor qilingan (uzrli sabab yoki xato yozuv).</summary>
    Cancelled = 2,
}

// ============================================================================
// A'ZOLIK TARIXI / TO'KILISHLAR (2026-08-17)
// ============================================================================

/// <summary>
/// O'quvchining guruhdagi a'zoligi bilan sodir bo'lgan HODISA turi
/// (<see cref="Zinnur.Domain.Entities.GroupMembershipEvent"/>).
///
/// ★ NIMA UCHUN <see cref="MemberStatus"/> YETARLI EMAS: u HOZIRGI holatni
/// bildiradi va o'zgarganda eskisi YO'QOLADI. Bu enum esa TARIXdagi
/// o'zgarish nuqtasini bildiradi — "3-avgustda muzlatilgan, 12-avgustda
/// qaytgan, 20-avgustda butunlay ketgan" zanjirini faqat shu yozib beradi.
///
/// 🔴 TARTIB MUHIM: bazaga <c>int</c> sifatida yoziladi. Yangi tur FAQAT
/// oxiriga qo'shiladi.
/// </summary>
public enum MembershipEventKind
{
    /// <summary>Guruhga qo'shildi (yangi yoki arxivdan qaytdi).</summary>
    Joined = 0,

    /// <summary>Muzlatildi (vaqtinchalik to'xtatildi).</summary>
    Paused = 1,

    /// <summary>Muzlatishdan qaytarildi.</summary>
    Resumed = 2,

    /// <summary>Guruhdan chiqarildi — HAQIQIY to'kilish.</summary>
    Stopped = 3,

    /// <summary>Boshqa guruhga ko'chirildi.</summary>
    Moved = 4,
}

/// <summary>
/// <see cref="Zinnur.Domain.Entities.SubstituteOffer"/> holati.
/// Tartib MUHIM — yangi qiymat FAQAT oxiriga.
/// </summary>
public enum SubstituteOfferStatus
{
    /// <summary>Taklif yuborilgan, hali javob yo'q.</summary>
    Sent = 0,

    /// <summary>Nomzod rozi bo'ldi — darsni oldi.</summary>
    Accepted = 1,

    /// <summary>Nomzod rad etdi.</summary>
    Declined = 2,

    /// <summary>Boshqa nomzod allaqachon rozi bo'lgani uchun bekor qilindi.</summary>
    Withdrawn = 3,
}

/// <summary>
/// <see cref="Zinnur.Domain.Entities.EnrollmentApplication"/> ning ish holati
/// (2026-08-28).
///
/// 🔴 TARTIB MUHIM: bazaga <c>int</c> sifatida yoziladi. Yangi qiymat FAQAT
/// oxiriga qo'shiladi — o'rtaga qo'yilsa eski qatorlarning MA'NOSI
/// o'zgarib ketardi.
///
/// ★ "O'CHIRILDI" HOLATI YO'Q VA BO'LMAYDI: ariza o'chirilmaydi (sabab
/// entity izohida — konversiya o'lchovi). <see cref="Rejected"/> uning
/// o'rnini bosadi.
/// </summary>
public enum EnrollmentApplicationStatus
{
    /// <summary>Yangi — hali hech kim ko'rmagan.</summary>
    New = 0,

    /// <summary>Bog'lanildi, javob kutilyapti.</summary>
    Contacted = 1,

    /// <summary>Guruhga qabul qilindi (ariza o'quvchiga aylandi).</summary>
    Enrolled = 2,

    /// <summary>Rad etildi yoki o'zi voz kechdi.</summary>
    Rejected = 3,
}

/// <summary>
/// O'quvchi balli manbasi (2026-10-23, ball tizimi). Qiymatlar va qoidalar —
/// <c>PointRules</c>; yozuvlarni <c>PointsSyncService</c> manba jadvallaridan yasaydi.
/// </summary>
public enum PointKind
{
    /// <summary>Darsga keldi (Present, Late, Partial).</summary>
    Present = 0,

    /// <summary>Darsga kelmadi.</summary>
    Absent = 1,

    /// <summary>Uzrli sabab bilan kelmadi — kamroq ayiriladi.</summary>
    Excused = 2,

    /// <summary>Ketma-ket qatnashish bonusi (4 va 8 darsda).</summary>
    StreakBonus = 3,

    /// <summary>Ustozning dars bahosi.</summary>
    LessonGrade = 4,

    /// <summary>Tekshirilgan uy vazifasi.</summary>
    Assignment = 5,

    /// <summary>Topshirilgan test.</summary>
    Test = 6,

    /// <summary>Dars videosi oxirigacha ko'rildi.</summary>
    VideoWatched = 7,

    /// <summary>
    /// Interaktiv darslik birligi yakunlandi (2026-10-29): mashqlarning birinchi
    /// urinishi foizidan 0–5 ball, birlikka bir marta.
    /// </summary>
    InteractiveUnit = 8,

    /// <summary>Interaktiv darslikning mini-testi (2026-10-29): birinchi topshiriq, 0–10.</summary>
    InteractiveTest = 9,

    /// <summary>
    /// Mustaqil o'quvchining KUNLIK seriyasi bonusi (2026-11-21): ketma-ket 3, 7,
    /// 14, 30 kun (keyin har 30 kun) o'qigani uchun — <c>DailyStreak</c>.
    /// </summary>
    DailyStreakBonus = 10,

    /// <summary>Kurator darsni "o'zlashtirdi" deb belgiladi (2026-11-21).</summary>
    LessonMastered = 11,

    /// <summary>Haftalik maqsad bajarildi — haftada 4 faol kun (Mustaqil, 2026-11-21).</summary>
    WeeklyGoal = 12,
}

/// <summary>
/// Tarif turi (2026-10-29, onlayn sotuv). Tartib MUHIM (bazaga int sifatida yoziladi).
/// </summary>
public enum PlanKind
{
    /// <summary>Mustaqil o'qish: video darslar va vazifalar, tasdiqlangach obuna ochiladi.</summary>
    SelfStudy = 0,

    /// <summary>Guruhda jonli darslar: tasdiqlangach pul balansga tushadi, guruhga o'quv bo'limi joylaydi.</summary>
    Group = 1,
}

/// <summary>Onlayn buyurtma holati (2026-10-29). Tartib MUHIM.</summary>
public enum PurchaseOrderStatus
{
    /// <summary>To'lov kutilmoqda — xodim tasdiqlashi kerak.</summary>
    Pending = 0,

    /// <summary>To'lov topildi va tasdiqlandi.</summary>
    Confirmed = 1,

    /// <summary>To'lov topilmadi — xodim rad etdi.</summary>
    Rejected = 2,

    /// <summary>O'quvchi o'zi bekor qildi.</summary>
    Cancelled = 3,
}

/// <summary>
/// Kuratorning dars bo'yicha qarori (Mustaqil, 2026-11-18). Tartib MUHIM:
/// qiymatlar bazaga <c>int</c> sifatida yoziladi, yangisi FAQAT oxiriga.
/// </summary>
public enum MasteryStatus
{
    /// <summary>Yaxshi o'zlashtirdi — keyingi dars ochiladi.</summary>
    Mastered = 0,

    /// <summary>Qayta ishlasin — keyingi dars yopiq qoladi, izoh majburiy.</summary>
    NeedsWork = 1,
}

/// <summary>O'zlashtirish jurnalidagi hodisa turi. Tartib MUHIM.</summary>
public enum MasteryEventKind
{
    /// <summary>Kurator «o'zlashtirdi» dedi.</summary>
    Mastered = 0,

    /// <summary>Kurator «qayta ishlasin» dedi.</summary>
    NeedsWork = 1,

    /// <summary>Administrator darsni istisno sifatida ochdi (sabab bilan).</summary>
    AdminUnlocked = 2,

    /// <summary>Administrator istisnoni bekor qildi.</summary>
    AdminUnlockRevoked = 3,
}

/// <summary>
/// Shaxsiy yozishmani begona xodim nimani ochgani (<c>DirectMessageAccessAudit</c>).
/// Tartib MUHIM — bazada son sifatida saqlanadi.
/// </summary>
public enum DirectMessageAccessKind
{
    /// <summary>Yozishma sahifasi (xabarlar ro'yxati).</summary>
    Thread = 0,

    /// <summary>Biriktirilgan fayl (rasm, ovoz, hujjat).</summary>
    Attachment = 1,
}

/// <summary>
/// Mustaqil o'quvchiga faolsizlik eslatmasi bosqichi (2026-11-25).
/// Tartib MUHIM: qiymat bazaga <c>int</c> sifatida yoziladi, yangisi FAQAT oxiriga.
/// </summary>
public enum NudgeStage
{
    /// <summary>1 kun faolsiz — yengil, progressga asoslangan turtki.</summary>
    Day1 = 0,

    /// <summary>2 kun — keyingi dars nomi bilan qiziqish.</summary>
    Day2 = 1,

    /// <summary>3 kun — o'quvchiga EMAS, kuratorga: shaxsiy murojaat qilsin.</summary>
    CuratorAlert = 2,

    /// <summary>5 kun — tugmali savol: nima xalaqit beryapti.</summary>
    Ask = 3,

    /// <summary>14 kun — oxirgi «joyingiz saqlanib turibdi» xabari.</summary>
    Final = 4,

    /// <summary>O'quvchi «keyinroq eslating» degan muddat tugadi.</summary>
    SnoozeReturn = 5,
}

/// <summary>O'quvchining eslatmadagi tugmaga javobi. Tartib MUHIM.</summary>
public enum NudgeResponse
{
    /// <summary>«Bugun davom etaman».</summary>
    ComingToday = 0,

    /// <summary>«3 kundan keyin eslating».</summary>
    Snooze = 1,

    /// <summary>«Qiyin bo'lyapti» — kuratorga darhol xabar.</summary>
    Hard = 2,

    /// <summary>«Vaqtim yo'q».</summary>
    Busy = 3,

    /// <summary>«Eslatmalarni o'chirish».</summary>
    OptOut = 4,
}
