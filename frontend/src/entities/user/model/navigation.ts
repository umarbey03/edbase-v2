import { lookup } from '@/shared/lib/lookup'
import type { UserRoleName } from '@/shared/types'
import type { IconName } from '@/shared/ui'

/**
 * Rol -> menyu va bosh sahifa xaritasi.
 *
 * NEGA `entities/user` da? Chunki buni IKKI joy o'qiydi: router guard'i
 * (`app/`) va yon menyu (`widgets/`). FSD'da widget `app/` dan import
 * qila olmaydi, shuning uchun umumiy bilim eng pastki mos qatlamga —
 * foydalanuvchi entity'siga qo'yilgan. Bu yerda faqat MA'LUMOT bor
 * (marshrut nomlari satr sifatida), router bog'liqligi yo'q.
 */
export interface NavItem {
  /** `vue-router` dagi marshrut nomi. */
  routeName: string
  label: string
  icon: IconName
}

/**
 * ════════════════════════════════════════════════════════════════════════
 * MENYU BO'LIMI — YIG'ILADIGAN GURUH (2026-08-18)
 * ════════════════════════════════════════════════════════════════════════
 *
 * Loyiha egasi: *"chap tarafdagi panellarni bo'limlar bo'yicha ajratishimiz
 * kerak — moliya, admin bo'limlari drop down ichida bo'lsin"*.
 *
 * ★ NEGA KERAK BO'LDI: admin menyusi 16 bandga yetdi va "moliya qayerda
 * edi?" degan savol har kuni takrorlanardi.
 *
 * ★ FAQAT MOLIYA VA ADMINISTRATOR AJRATILGAN (loyiha egasi aniqlashtirdi,
 * 2026-08-18): o'quv bo'limi bandlari — menyuning ASOSIY qismi, ular
 * sarlavhasiz va yassi turadi. Sarlavha faqat haqiqatan BOSHQA
 * mas'uliyat doirasidagi va faqat adminda ko'rinadigan ikki bo'limda
 * ma'noli; kundalik ish bandlarini sarlavha ostiga olish ularni
 * "ixtiyoriy qism"dek ko'rsatardi.
 *
 * ★ `label` BO'SH BO'LSA — SARLAVHASIZ, YASSI chiziladi.
 */
export interface NavSection {
  key: string
  /** Bo'sh bo'lsa — sarlavhasiz, yassi ro'yxat. */
  label: string
  icon: IconName | null
  /**
   * Ochib-yopiladimi (loyiha egasi, 2026-08-18: *"o'quv bo'limi
   * tablarini drop down qilish shart emas"*).
   *
   * ★ NEGA HAMMASI EMAS: o'quv bo'limi bandlari — KUNDALIK ish. Ular
   * yopiq tursa, eng ko'p ishlatiladigan bandga har safar bitta
   * ortiqcha bosish qo'shilardi. Moliya va tizim sozlamalari esa
   * kamdan-kam ochiladi — ular yopiq turgani ma'qul.
   *
   * Sarlavha baribir ko'rinadi: bo'limlar KO'Z bilan ajralib turishi
   * kerak, faqat yig'ilishi shart emas.
   */
  collapsible: boolean
  items: NavItem[]
}

/**
 * O'QUVCHI — pastki 5 tab (Telegram Mini App karkasi).
 *
 * ★ TARTIB, NOM va IKONKA eski ilovadan (`student.html`, `<nav class="tabbar">`)
 * AYNAN ko'chirilgan va O'ZGARTIRILMAYDI. Bugungi o'quvchilar shu beshtasini
 * yodlab olishgan; nomni "yaxshilash" yoki tartibni almashtirish ular uchun
 * qayta o'rganish demakdir.
 *
 * 🔴 2026-10-31 — LOYIHA EGASINING QARORI BILAN O'ZGARDI: «Kalendar» o'rniga
 *   «Vazifalar» (o'quvchining eng ko'p qiladigan ishi; ilgari unga «O'quv»
 *   ichidan kirilardi). Jadval bosh sahifadagi «Shu hafta» qatorida, to'liq
 *   kalendar esa «Guruhim» → «Dars jadvali» orqali ochiladi.
 *
 * Xodim menyusidan farqli o'laroq bu ro'yxat yon menyuda emas, `StudentTabBar`
 * da chiziladi — lekin manba bitta bo'lishi uchun shu yerda turadi.
 */
const STUDENT_NAV: NavItem[] = [
  { routeName: 'student-home', label: 'Bosh sahifa', icon: 'home' },
  { routeName: 'student-learn', label: 'O‘quv', icon: 'book' },
  { routeName: 'student-assignments', label: 'Vazifalar', icon: 'clipboard' },
  { routeName: 'student-rating', label: 'Reyting', icon: 'chart' },
  { routeName: 'student-chat', label: 'Chat', icon: 'message-circle' },
]

/**
 * MUSTAQIL O'QUVCHI — 4 tab (2026-10-23, mustaqil o'qish obunasi).
 *
 * Guruh o'quvchisining 5 tabi O'ZGARMAYDI (yuqoridagi izoh). Mustaqil
 * o'quvchida jonli dars ham, chat ham yo'q — "Kalendar" va "Chat" o'rniga
 * "Profil" (obuna holati va to'lovlar tarixi shu yerda). Tartib qolgan
 * bandlar uchun AYNAN yuqoridagidek.
 */
export const SELF_STUDY_NAV: NavItem[] = [
  { routeName: 'student-home', label: 'Bosh sahifa', icon: 'home' },
  { routeName: 'student-learn', label: 'O‘quv', icon: 'book' },
  { routeName: 'student-assignments', label: 'Vazifalar', icon: 'clipboard' },
  /*
    ★ 2026-11-18 — «YORDAMCHI» (24/7 kurator chati) «Reyting» o'rnida.
    Mustaqil tarifining asosiy va'dasi — biriktirilgan kurator bilan yozishma
    (matn, ovoz, rasm). Pastki panelda 5 tabdan oshsa telefonda sig'maydi,
    reyting esa bosh sahifadagi ball kartasidan ochiladi (`MyPointsCard`).
  */
  { routeName: 'student-chat', label: 'Yordamchi', icon: 'message-circle' },
  { routeName: 'student-profile', label: 'Profil', icon: 'user' },
]

/**
 * MEHMON — 2 tab (2026-10-29, onlayn sotuv): saytda o'zi ro'yxatdan o'tgan,
 * hali na guruhi, na obunasi bor o'quvchi. Unga ochiq narsa — tariflar va
 * o'z profili; darslar to'lov tasdiqlangach ochiladi.
 */
export const GUEST_NAV: NavItem[] = [
  { routeName: 'student-plans', label: 'Tariflar', icon: 'award' },
  { routeName: 'student-profile', label: 'Profil', icon: 'user' },
]

/*
  ★ "Chatlar" — eski `teacher.html` menyusidagi band (657-qator). U yerda
  AYNAN "Tekshirish" dan KEYIN turgan, shu nisbiy o'rni saqlandi. Mavjud
  bandlarning nomi ham, o'zaro tartibi ham TEGILMAGAN.

  ★ "DARSGA KIRMAGANLAR" QO'SHILDI (2026-08-18). Marshrut allaqachon
  `STAFF_AND_MANAGERS` edi va server ham o'quvchidan boshqa hammaga
  ruxsat beradi (`AbsenteesController` izohi: *"qo'ng'iroqlarni amalda
  kurator va ustoz qiladi"*), lekin band FAQAT o'quv bo'limi menyusida
  turardi — ya'ni sahifa asosiy foydalanuvchisiga KO'RINMASDI va unga
  faqat manzilni qo'lda yozib kirish mumkin edi.
*/
const TEACHER_NAV: NavItem[] = [
  { routeName: 'teacher-home', label: 'Bosh sahifa', icon: 'graduation' },
  { routeName: 'teacher-groups', label: 'Guruhlarim', icon: 'users' },
  { routeName: 'teacher-sessions', label: 'Darslarim', icon: 'calendar' },
  { routeName: 'manage-absentees', label: 'Darsga kirmaganlar', icon: 'user-x' },
  { routeName: 'teacher-grading', label: 'Tekshirish', icon: 'clipboard' },
  // Ish stoli (2026-11-20): Mustaqil o'quvchilar va yozishma bir joyda — ustoz kurator bo'lsa ham shu yerda.
  { routeName: 'teacher-workspace', label: 'Ish stoli', icon: 'user-check' },
  { routeName: 'teacher-group-chats', label: 'Guruh chatlari', icon: 'chat' },
  // "Savollar" olib tashlandi (2026-11-18): shaxsiy yozishmani faqat kurator olib boradi.
]

/*
  METODIST (2026-11-30): ustoz va kuratorlarga "Ustozlar guruhi" orqali dars
  o'tadi, barcha darslarni kuzatadi, yozuvlarni ko'radi va tahlil yozadi.
  Moliya, foydalanuvchilar va o'quvchi boshqaruvi bu menyuda YO'Q — server
  ham ularni metodistga bermaydi.
*/
const METHODIST_NAV: NavItem[] = [
  { routeName: 'teacher-sessions', label: 'Darslar', icon: 'calendar' },
  { routeName: 'teacher-groups', label: 'Ustozlar guruhlari', icon: 'users' },
  { routeName: 'manage-recordings', label: 'Yozuvlar va tahlil', icon: 'camera' },
]

/**
 * Kurator menyusi ustoznikidan FARQ QILADI — eski `teacher.html` dagi
 * `{% if user.role == 'assistant' %}` shartlari bo'yicha:
 *   • "Kuratorlik" FAQAT kuratorda (ustozda yo'q);
 *   • ustozda "Tekshirish" va "Chatlar" bor edi — v2 da ular
 *     "Vazifalar" (baholash) va "Savollar" (DM) ga to'g'ri keladi.
 *
 * "Darslarim" — v2 qo'shimchasi: eski panelda darslar faqat guruh ichidagi
 * "Darslar" tabida edi. Menyudan OLIB TASHLANMADI, chunki u ishlaydigan
 * sahifa va uni yo'qotish funksiyani kamaytirardi; qo'shimcha band esa
 * mavjud bandlarning tartibi va nomini buzmaydi.
 *
 * ★ "CHATLAR" KURATORGA HAM BERILDI — eski ilovadan ATAYLAB farq.
 * Eskisida bu band `{% if user.role != 'assistant' %}` shartida edi, ya'ni
 * kurator guruh chatiga faqat guruh sahifasidagi "Chat" tabi orqali kirardi.
 * v2 da esa KURATOR OQIMI (`Curator` kanali) — modelning teng huquqli yarmi:
 * o'quvchi kuratorga alohida yozadi va u xabarlarni ustoz KO'RMAYDI. Ya'ni
 * kuratorda "barcha chatlarim bitta joyda" ekrani ustozdagidan kam kerak
 * emas. Server ham unga aynan shu kanal qatorlarini beradi.
 *
 * ★ "TEKSHIRISH" KURATORGA HAM BERILDI (2026-08-18). Sabab eski ilova
 * emas, BUGUNGI model: `Group.AssignmentGraderRole` ning STANDART qiymati
 * `Both` va `AssignmentsController.GradeRoles` da `Assistant` bor — ya'ni
 * kurator standart holatda ham tekshiruvchi. Marshrut (`roles: STAFF`)
 * ham unga ochiq edi; faqat menyu bandi yo'q edi va kurator vazifalarni
 * har guruhga alohida kirib, "Vazifalar" tabidan qidirishga majbur
 * bo'lardi. O'quv bo'limi guruhda "tekshiruvchi — kurator" deb belgilasa,
 * bu bandsiz uning navbati umuman ko'rinmasdi.
 *
 * ★ "DARSGA KIRMAGANLAR" — sabab `TEACHER_NAV` dagi bilan AYNI; kuratorda
 * u ayniqsa muhim, chunki qo'ng'iroqlarni AMALDA aynan kurator qiladi.
 */
/*
  🔴 2026-11-18 — KURATOR PANELI QAYTA TUZILDI (loyiha egasi): *"kurator
  endi dars o'tmaydi, faqat o'quvchilar savollariga javob beradi; chat va
  savollar aralashib yotibdi"*. Yuqoridagi tarixiy izohlar ESKI menyu
  haqida — endigi tartib ish oqimi bo'yicha:
    1) Navbat — kim kutyapti (savollar + vazifalar + Mustaqil baholash);
    2) Suhbatlar — o'quvchi bilan SHAXSIY yozishma (ilgari "Savollar");
    3) Tekshirish — uy vazifalari;
    4) Mustaqil o'quvchilar — dars o'zlashtirilganini belgilash;
    5) Guruh chatlari — guruhning UMUMIY suhbati (ilgari "Chatlar" —
       nomi shaxsiy yozishma bilan adashtirilardi);
    6) Guruhlarim — o'quvchini topish uchun.
  OLIB TASHLANDI: "Bosh sahifa" (bugungi darslar), "Darslarim",
  "Kuratorlik", "Darsga kirmaganlar" — dars o'tilmagach ma'nosiz.
  Sahifalarning O'ZI o'chirilmadi (manzil bo'yicha ochiladi).
*/
/*
  ★ 2026-11-20 — «ISH STOLI» (loyiha egasi: "kurator u yoqdan bu yoqqa
  yugurib qolyapti"). Navbat, Suhbatlar, Tekshirish va Mustaqil o'quvchilar
  BITTA oynaga birlashdi: chapda — kim nimani kutyapti, o'ngda — o'quvchining
  yozishmasi, savollari, vazifalari va dars qarori. Eski sahifalar o'chirilmadi
  (manzil bo'yicha ochiladi), faqat menyudan olindi.
*/
const ASSISTANT_NAV: NavItem[] = [
  { routeName: 'teacher-workspace', label: 'Ish stoli', icon: 'clipboard' },
  { routeName: 'community', label: 'Hamjamiyat', icon: 'users' },
  { routeName: 'teacher-group-chats', label: 'Guruh chatlari', icon: 'chat' },
  { routeName: 'teacher-groups', label: 'Guruhlarim', icon: 'users' },
]

/*
  TARTIB eski `academic.html` menyusidan: Guruhlar -> Foydalanuvchilar ->
  Testlar -> Dars yozuvlari -> Kurs quruvchi. "Jonli darslar" va "Uy
  vazifalari" — v2 qo'shimchalari, ular eski bandlarning KETMA-KETLIGINI
  buzmasligi uchun oxiriga qo'yilgan.

  ★ "TO'LOVLAR" VA "MOLIYA" BU YERDA YO'Q (loyiha egasi, 2026-08-15):
  *"to'lovlar va moliya qismi o'quv bo'limi uchun kerak emas, u qismi admin
  panelda bo'lsa yetadi"*. Ikkalasi endi FAQAT `ADMIN_NAV`da — "Tizim
  sozlamalari" bilan AYNI mulohaza (moliyaviy ma'lumot — o'quv jarayoni
  emas, markaz boshqaruvi).

  ★ "Dars yozuvlari" — eski `academic.html` menyusining 481-qatoridagi band
  (`showPage('recordings')`, `#i-video` ikonkasi). U yerda AYNAN "Testlar" dan
  KEYIN turgan, shu nisbiy o'rni saqlandi. Mavjud bandlarning nomi ham,
  o'zaro tartibi ham TEGILMAGAN.

  "Kurs quruvchi" nomi ham eskisidan: v2 da "Kurs kontenti" deb o'zgartirilgan
  edi, lekin o'quv bo'limi xodimi menyuda o'sha eski so'zni qidiradi.
*/
const MANAGE_NAV: NavItem[] = [
  { routeName: 'manage-groups', label: 'Guruhlar', icon: 'grid' },
  { routeName: 'manage-users', label: 'Foydalanuvchilar', icon: 'users' },
  /*
    "Arizalar" — v2 qo'shimchasi (2026-08-28): landing sahifadagi «Kursga
    yozilish» formasidan kelgan so'rovlar.

    ★ "Foydalanuvchilar" dan KEYIN, "Testlar" dan OLDIN: ariza —
      foydalanuvchi bo'lishga NOMZOD, ya'ni u aynan shu bandning
      davomi. Operator ariza bilan ishlagach, o'quvchini yuqoridagi
      "Foydalanuvchilar" bo'limidan qo'shadi — ikkala band yonma-yon
      turgani shu oqimni qisqartiradi.
  */
  { routeName: 'manage-applications', label: 'Arizalar', icon: 'note' },
  // Onlayn buyurtmalar (2026-10-29) — arizalar yonida: ikkalasi ham saytdan keladi.
  { routeName: 'manage-orders', label: 'Buyurtmalar', icon: 'clipboard' },
  /*
    Mustaqil tarif paneli (2026-11-19): o'quvchilar, kuratorlar, vazifalar va
    yozishmalar bir joyda; kurator shu yerda biriktiriladi.

    ★ ILGARI bu yerda `teacher-self-study` turardi, lekin u
      `ACADEMIC_SECTION_ROUTES` da yo'q edi va `pick()` uni JIMGINA tashlab
      yuborardi — ya'ni band o'quv bo'limi menyusida umuman ko'rinmasdi.
      Kuratorning o'z ro'yxati (`teacher-self-study`) o'z menyusida qoladi.
  */
  { routeName: 'manage-self-study', label: 'Mustaqil tarif', icon: 'user-check' },
  { routeName: 'community', label: 'Hamjamiyat', icon: 'chat' },
  { routeName: 'manage-tests', label: 'Testlar', icon: 'award' },
  /*
    Ikonka `camera` — bu AYNAN eski sprite'dagi `#i-video` shakli (chapda
    to'rtburchak kadr, o'ngda uchburchak). `AppIcon` da u allaqachon shu nom
    bilan mavjud, shuning uchun bir xil chiziqni ikkinchi nom ostida
    takrorlash o'rniga mavjudi ishlatildi.
  */
  { routeName: 'manage-recordings', label: 'Dars yozuvlari', icon: 'camera' },
  /*
    "Kutubxona" — v2 qo'shimchasi (2026-09-09): jonli darsda ekran
    ulashuvi o'rniga ko'rsatiladigan PDF kitoblar. "Dars yozuvlari" dan
    KEYIN: ikkalasi ham dars materiali, biri o'tgan dars, biri kelgusi.
  */
  { routeName: 'manage-library', label: 'Kutubxona', icon: 'book' },
  /*
    "Ustozlar holati" — v2 qo'shimchasi (2026-08-17): kunlik "darsga o'ta
    olasizmi?" tasdiqlash + o'rinbosar tizimi paneli. "Uy vazifalari" dan
    OLDIN qo'yildi: ikkalasi ham kundalik nazorat oqimi, lekin bu band
    ertalabki eng birinchi tekshiriladigan narsa bo'lgani uchun yuqoriroq.
  */
  { routeName: 'manage-teacher-availability', label: 'Ustozlar holati', icon: 'user-check' },
  /*
    "Darsga kirmaganlar" — v2 qo'shimchasi (2026-08-18, o'quv bo'limi
    so'rovi). "Ustozlar holati" dan KEYIN, "To'kilishlar" dan OLDIN:
    uchalasi ham nazorat oqimi, lekin tartib ertalabki ish ketma-ketligi
    bo'yicha — avval "ustozlar keladimi?", keyin "o'quvchilar keldimi?",
    keyin haftalik/oylik to'kilish tahlili.
  */
  { routeName: 'manage-absentees', label: 'Darsga kirmaganlar', icon: 'user-x' },
  /*
    "To'kilishlar" — v2 qo'shimchasi (2026-08-17): o'quvchilarning guruhdan
    ketishi/muzlatilishi/ko'chirilishi hisoboti. "Ustozlar holati" dan
    KEYIN: ikkalasi ham kundalik nazorat, lekin to'kilish haftalik/oylik
    ko'rib chiqiladigan ko'rsatkich, ertalabki tekshiruv emas.
  */
  { routeName: 'manage-attrition', label: 'To‘kilishlar', icon: 'chart' },
  /*
    "Jarimalar" — v2 qo'shimchasi (2026-08-18): ustoz/kurator intizomi
    (kech boshlangan va o'tilmagan darslar). To'kilishlardan KEYIN:
    ikkalasi ham nazorat hisoboti, lekin jarima oylikka ta'sir qiladi
    va kamroq ochiladi.
  */
  { routeName: 'manage-penalties', label: 'Jarimalar', icon: 'wallet' },
  { routeName: 'manage-courses', label: 'Kurs quruvchi', icon: 'file-text' },
  { routeName: 'manage-sessions', label: 'Jonli darslar', icon: 'calendar' },
  { routeName: 'manage-assignments', label: 'Uy vazifalari', icon: 'clipboard' },
  /*
    "Xabarlar" — v2 qo'shimchasi (2026-08-16): guruhlarga Telegram/platforma
    chati orqali xabar yuborish paneli. Eski ilovada bunday bo'lim yo'q edi,
    shuning uchun "qayerga qo'yish kerak" degan meros qarori yo'q — mavjud
    "Uy vazifalari" dan KEYIN, "Sozlamalar" dan OLDIN qo'yildi: ikkalasi ham
    kundalik ISH oqimi (vazifa berish, xabar yuborish), sozlamalar esa
    kamdan-kam ochiladigan TAYYORGARLIK bo'limi.
  */
  { routeName: 'manage-broadcasts', label: 'Xabarlar', icon: 'send' },
  /*
    O'quv jarayoni sozlamalari (dars tahlili mezonlari, guruh
    yo'nalishlari). Nom va ikonka endi shunchaki "Sozlamalar" / `sliders`
    (loyiha egasi, 2026-08-15) — Admin'ning "Tizim sozlamalari" bandi bilan
    AYNAN bir xil ikonka, ATAYLAB: ikkalasi ham "sozlamalar" tushunchasi,
    va Academic roli ularni hech qachon BIRGA ko'rmaydi (`MANAGE_NAV` da
    faqat shu band bor, `manage-settings` esa `ADMIN_ONLY`). Admin roli
    ikkalasini bitta menyuda ko'radi (`ADMIN_NAV = [...MANAGE_NAV, ...,
    manage-settings]`) — bu qabul qilingan holat, ikonka to'qnashuvi emas.
  */
  { routeName: 'manage-academic-settings', label: 'Sozlamalar', icon: 'sliders' },
]

/*
  ADMIN menyusi = o'quv bo'limi menyusi + moliyaviy bandlar + sozlamalar.

  ★ `MANAGE_NAV` NUSXA QILINMAYDI, ustiga qo'shiladi: eski `academic.html`
  dan ko'chirilgan bandlarning TARTIBI ham, NOMI ham shu bilan o'z-o'zidan
  saqlanadi. Ro'yxatni qo'lda qayta yozsak, kelajakda `MANAGE_NAV` ga
  qo'shilgan band adminda paydo bo'lmay qolardi.

  ★ "To'lovlar"/"Moliya" VA "Tizim sozlamalari" AYNAN OXIRIDA: ular
  kundalik o'quv jarayoni emas, va boshiga qo'yilsa o'quv bo'limi xodimi
  bilan bitta kompyuterda ishlaydigan admin uchun menyu "siljib ketgan"dek
  ko'rinardi.

  ★ FAQAT ADMIN: `/api/v1/settings/*`, `/api/v1/payments/*`, `/api/v1/finance/*`
  serverda `[Authorize(Roles = "Admin")]`. O'quv bo'limiga ko'rsatilsa,
  bosgan zahoti 403 olardi.
*/
const ADMIN_NAV: NavItem[] = [
  ...MANAGE_NAV,
  { routeName: 'manage-payments', label: 'To‘lovlar', icon: 'star' },
  { routeName: 'manage-finance', label: 'Moliya', icon: 'chart' },
  { routeName: 'manage-payroll', label: 'Oylik hisoblash', icon: 'wallet' },
  { routeName: 'manage-settings', label: 'Tizim sozlamalari', icon: 'sliders' },
]

/* ════════════════════════════════════════════════════════════════════════
   BO'LIMLAR (2026-08-18)

   ★ BANDLAR QAYTA YOZILMAYDI, mavjud massivlardan AJRATIB olinadi
   (`pick`): shu tufayli band nomi yoki ikonkasi yuqorida o'zgarsa, bu
   yerda o'z-o'zidan yangilanadi va ikki manba paydo bo'lmaydi.

   ★ "Boshqaruv paneli" BO'LIMDAN TASHQARIDA, eng tepada: u kirish
   nuqtasi — uni ochib-yopiladigan guruh ichiga yashirish har kuni bir
   ortiqcha bosish demakdir.
   ════════════════════════════════════════════════════════════════════════ */

/** Marshrut nomlari bo'yicha bandlarni AYNI tartibda ajratib oladi. */
function pick(source: NavItem[], routeNames: string[]): NavItem[] {
  return routeNames
    .map((name) => source.find((item) => item.routeName === name))
    .filter((item): item is NavItem => item !== undefined)
}

/**
 * O'quv bo'limining bandlari — Academic'da BUTUN menyu, Admin'da esa
 * moliya/tizim bandlaridan ajratilgan qism.
 */
const ACADEMIC_SECTION_ROUTES = [
  'manage-groups',
  'manage-users',
  'manage-applications',
  'manage-orders',
  'manage-self-study',
  'community',
  'manage-teacher-availability',
  'manage-absentees',
  'manage-attrition',
  'manage-penalties',
  'manage-sessions',
  'manage-assignments',
  'manage-tests',
  'manage-recordings',
  'manage-library',
  'manage-courses',
  'manage-broadcasts',
  'manage-academic-settings',
]

function academicSection(source: NavItem[]): NavSection {
  return {
    key: 'academic',

    /*
      ★ SARLAVHASIZ (loyiha egasi, 2026-08-18: *"o'quv bo'limi deb
        yozilgani kerak emas"*): bu bandlar menyuning ASOSIY qismi va
        ular boshqa hech nima bilan chalkashmaydi. Sarlavha faqat
        "Moliya" va "Administrator" da qoladi — o'sha ikkitasi
        haqiqatan AJRATILISHI kerak, chunki ular boshqa mas'uliyat
        doirasi va faqat adminda ko'rinadi.
    */
    label: '',
    icon: null,
    collapsible: false,
    items: pick(source, ACADEMIC_SECTION_ROUTES),
  }
}

/** Sarlavhasiz yassi bo'lim — kam bandli rollar uchun. */
function flat(items: NavItem[]): NavSection[] {
  return [{ key: 'main', label: '', icon: null, collapsible: false, items }]
}

const SECTIONS_BY_ROLE: Record<UserRoleName, NavSection[]> = {
  Student: flat(STUDENT_NAV),
  Teacher: flat(TEACHER_NAV),
  Assistant: flat(ASSISTANT_NAV),
  Methodist: flat(METHODIST_NAV),

  Academic: [
    academicSection(MANAGE_NAV),
  ],

  Admin: [
    academicSection(ADMIN_NAV),
    {
      /*
        ★ MOLIYA — FAQAT ADMINDA: `/api/v1/payments/*`, `/api/v1/finance/*`
        va `/api/v1/payroll/*` serverda `[Authorize(Roles = "Admin")]`.
        Jarima esa YUQORIDA, o'quv bo'limida qoladi — u oylikka ta'sir
        qilsa ham, uni o'quv bo'limi kiritadi va ko'radi.
      */
      key: 'finance',
      label: 'Moliya',
      icon: 'wallet',

      // Kamdan-kam ochiladi — yopiq turgani ma'qul.
      collapsible: true,
      items: pick(ADMIN_NAV, ['manage-payments', 'manage-finance', 'manage-payroll']),
    },
    {
      key: 'admin',
      label: 'Administrator',
      icon: 'sliders',
      collapsible: true,
      items: pick(ADMIN_NAV, ['manage-settings']),
    },
  ],
}

/**
 * ★ YASSI RO'YXAT BO'LIMLARDAN CHIQARILADI, alohida saqlanmaydi: global
 * qidiruv va marshrut tekshiruvi shu ro'yxatga tayanadi. Ikki manba
 * bo'lsa, yangi band biriga qo'shilib ikkinchisida yo'q bo'lardi.
 */
const NAV_BY_ROLE: Record<UserRoleName, NavItem[]> = {
  Student: SECTIONS_BY_ROLE.Student.flatMap((s) => s.items),
  Teacher: SECTIONS_BY_ROLE.Teacher.flatMap((s) => s.items),
  Assistant: SECTIONS_BY_ROLE.Assistant.flatMap((s) => s.items),
  Academic: SECTIONS_BY_ROLE.Academic.flatMap((s) => s.items),
  Admin: SECTIONS_BY_ROLE.Admin.flatMap((s) => s.items),
  Methodist: SECTIONS_BY_ROLE.Methodist.flatMap((s) => s.items),
}

/**
 * Har rolning BOSH sahifasi. Ilgari hamma `StudentHomePage` ga tushardi —
 * "barcha akkauntlardan bir xil joyga kiryapti" muammosining sababi shu edi.
 */
const HOME_BY_ROLE: Record<UserRoleName, string> = {
  Student: 'student-home',
  Teacher: 'teacher-home',
  Assistant: 'teacher-workspace',

  /*
    ⚠️ BOSHQARUV PANELI OLIB TASHLANDI (loyiha egasi, 2026-08-18:
    *"boshqaruv paneli ham kerak emas"*) — bosh sahifa yana "Guruhlar".

    Sahifaning O'ZI (`manage-dashboard`) o'chirilmadi: marshrut joyida
    turibdi va manzil bo'yicha ochiladi, faqat menyuda ko'rinmaydi.
    Uni butunlay o'chirish oson, lekin qaytarish qiyinroq — shuning
    uchun avval faqat ko'rinishdan olib tashlandi.
  */
  Academic: 'manage-groups',
  Admin: 'manage-groups',
  Methodist: 'teacher-sessions',
}

/** Rol noma'lum bo'lsa (backend yangi rol qo'shsa) — eng kam huquqli ko'rinish. */
const FALLBACK_ROUTE = 'student-home'

const EMPTY_NAV: NavItem[] = []

export function navItemsForRole(role: string | null): NavItem[] {
  if (role === null) return EMPTY_NAV
  return lookup(NAV_BY_ROLE, role, EMPTY_NAV)
}

const EMPTY_SECTIONS: NavSection[] = []

/** Yon menyu uchun — bo'limlarga bo'lingan ko'rinish. */
export function navSectionsForRole(role: string | null): NavSection[] {
  if (role === null) return EMPTY_SECTIONS
  return lookup(SECTIONS_BY_ROLE, role, EMPTY_SECTIONS)
}

export function homeRouteFor(role: string | null): string {
  if (role === null) return FALLBACK_ROUTE
  return lookup(HOME_BY_ROLE, role, FALLBACK_ROUTE)
}
