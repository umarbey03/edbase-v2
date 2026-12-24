import type { MascotMood } from '@/features/mascot'
import { formatTime, isSameDay } from '@/shared/lib/datetime'
import { formatSum } from '@/shared/lib/money'
import { truncate } from '@/shared/lib/text'
import type {
  AttendanceSummaryDto,
  LiveSessionDto,
  StudentAssignmentDto,
} from '@/shared/types'

/**
 * ════════════════════════════════════════════════════════════════════════
 * «NURI» NIMA DEYDI — HOLATNI TANLASH QOIDASI (2026-08-30)
 * ════════════════════════════════════════════════════════════════════════
 *
 * Bu fayl — salomlashuvning butun MAZMUNI. U ATAYLAB SOF FUNKSIYA:
 * so'rov ham, `ref` ham, `Date.now()` ham yo'q — hamma narsa kiruvchi
 * `GreetingInput` dan keladi.
 *
 * ★ NEGA SHUNDAY: "qaysi vaziyatda nima deymiz" — mahsulot qarori va u
 *   vaqt o'tib eng ko'p o'zgaradigan qism. Sof funksiya bo'lgani uchun
 *   uni o'qish, jadval sifatida ko'rib chiqish va sinash uchun na server,
 *   na brauzer kerak.
 *
 * ══════════════════════════════════════════════════════════════════════
 * 🔴 BITTA HOLAT — BITTA GAP. RO'YXAT TARTIBI = USTUVORLIK.
 *
 * O'quvchida bir vaqtda uchta sabab ham bo'lishi mumkin (o'tgan darsni
 * qoldirgan + vazifasi kechikkan + qarzi bor). Uchalasini bitta pufakka
 * yozish salomlashuvni HISOBOTGA aylantirardi — maskotning butun ma'nosi
 * esa aynan hisobot bo'lmaslikda. Shuning uchun pastdagi ro'yxat
 * yuqoridan pastga tekshiriladi va BIRINCHI mos kelgani g'olib bo'ladi.
 *
 * Tartib "eng shoshilinch — eng yuqorida" emas, "eng KO'P NARSANI HAL
 * QILADIGANI eng yuqorida" bo'yicha qurilgan:
 *
 *   1. tanishuv  — birinchi kirish. Bir marta bo'ladi va uni hech nima
 *                  bosib ketmasligi kerak.
 *   2. jonli     — dars AYNI HOZIR ketyapti. Vaqtga bog'liq yagona holat:
 *                  bir daqiqadan keyin bu gapning ma'nosi qolmaydi.
 *   3. qoldirgan — o'tgan darsga kelmagan. Markazning eng qimmat
 *                  ko'rsatkichi — to'kilish (`manage-attrition`,
 *                  `manage-absentees` panellari aynan shu uchun bor).
 *                  Qaytib kelmagan o'quvchi vazifa ham qilmaydi, pul ham
 *                  to'lamaydi — ya'ni bu gap qolgan hammasidan ustun.
 *   4. kechikkan — vazifa muddati o'tib ketyapti.
 *   5. bugun     — bugun darsi bor (hali boshlanmagan).
 *   6. vazifa    — topshirilmagan vazifa bor (muddati hali bor).
 *   7. qarz      — to'lov qarzi. ENG PASTDA ataylab: pul haqidagi gap
 *                  o'quv motivatsiyasini ko'taradigan gapni hech qachon
 *                  bosib ketmasligi kerak.
 *   8. seriya    — hech qanday muammo yo'q va maqtash uchun sabab bor.
 *   9. salom     — zaxira. Ma'lumot kelmasa ham ekran DOIM ishlaydi.
 * ══════════════════════════════════════════════════════════════════════
 *
 * ★ MUROJAAT "SIZ" DA VA «OPA» BILAN (loyiha egasi, 2026-12-24): Nuri
 *   HAMMAGA «{Ism} opa» deydi va shirin, hurmatli gapiradi. Ilgari "sen"
 *   edi — kattalarga qo'pol eshitilardi. Yangi gap yozilsa ham shu qoida:
 *   "sen" shakli (-san, -ding, -ng) ishlatilmaydi.
 */

/** Tanlangan holat kaliti — ekranda ko'rinmaydi, sozlash va tahlil uchun. */
export type GreetingKey =
  | 'mehmon'
  | 'tanishuv'
  | 'jonli'
  | 'qoldirgan'
  | 'kechikkan'
  | 'bugun'
  | 'vazifa'
  | 'qarz'
  | 'seriya'
  | 'salom'

export interface GreetingMessage {
  key: GreetingKey
  /** Pufak ichidagi matn — harfma-harf yoziladi. */
  text: string
}

export interface GreetingInput {
  /** `User.fullName` — birinchi so'zi murojaat sifatida ishlatiladi. */
  fullName: string
  /**
   * Shu qurilmada shu o'quvchi ILGARI salomlashganmi
   * (`hasGreetedBefore`).
   */
  greetedBefore: boolean
  now: Date
  /** Hozir ketayotgan dars. Bo'lmasa — `null`. */
  liveSession: LiveSessionDto | null
  /** Eng yaqin kelayotgan dars. Bo'lmasa — `null`. */
  nextSession: LiveSessionDto | null
  /** Davomat xulosasi. So'rov muvaffaqiyatsiz bo'lsa — `null`. */
  attendance: AttendanceSummaryDto | null
  /** O'quvchining vazifalari. So'rov muvaffaqiyatsiz bo'lsa — `null`. */
  assignments: StudentAssignmentDto[] | null
  /** To'lov qarzi. `null` — ma'lumot yo'q yoki o'quvchi to'lovdan istisno. */
  debt: number | null
  /**
   * O'quvchi turi (2026-10-29): guruh, mustaqil yoki mehmon (na guruhi,
   * na obunasi bor). Noma'lum bo'lsa — `group` (eski xatti-harakat).
   */
  audience: 'group' | 'self' | 'guest'
}

/**
 * Murojaat uchun BIRINCHI so'z.
 *
 * ★ EVRISTIKA, QOIDA EMAS — va bu ochiq tan olinadi. Bazada yagona
 *   "To'liq ism" maydoni bor (`UserFormDialog`), ya'ni "ism qayerda
 *   turadi" degan shartnoma YO'Q. O'zbekistonda bunday maydonga odatda
 *   "Ism Familiya" yoziladi, shuning uchun birinchi so'z olinadi.
 *
 * ★ XATO BO'LSA HAM ZARARSIZ: eng yomon holatda maskot familiya bilan
 *   murojaat qiladi. Shuning uchun bu yerda "aqlli" tahlil (familiya
 *   qo'shimchalarini topish va h.k.) ATAYLAB yozilmadi — u ba'zi
 *   ismlarda to'g'ri, ba'zilarida kulgili natija berardi.
 *
 * ★ UZUNLIK CHEGARASI: maydon erkin matn va u yerda bir so'zli uzun
 *   yozuv bo'lishi mumkin — pufakni cho'zib yubormasin.
 */
function firstNameOf(fullName: string): string {
  const word = fullName.trim().split(/\s+/)[0] ?? ''
  return truncate(word, 20)
}

/**
 * «Zuhra opa, sizni …» yoki ism bo'lmasa «Opa, sizni …».
 *
 * ★ GAPLAR KICHIK HARF BILAN yoziladi — ular DOIM murojaatdan keyin
 * keladi. Ism yo'q holat kamdan-kam, lekin REAL — `fullName` bo'sh
 * bo'lishi mumkin.
 */
function addressed(firstName: string, sentence: string): string {
  return firstName.length === 0 ? `Opa, ${sentence}` : `${firstName} opa, ${sentence}`
}

/** Dars BUGUNMI (mahalliy kun bo'yicha). */
function startsToday(session: LiveSessionDto, now: Date): boolean {
  const start = new Date(session.scheduledStart)
  if (Number.isNaN(start.getTime())) return false
  return isSameDay(start, now)
}

/**
 * Hali BOSHLANMAGAN vazifalar.
 *
 * ★ `canSubmit` SERVER QARORI va u qayta hisoblanmaydi (`assignmentState`
 *   dagi bilan AYNI mulohaza): qulflangan dars, yopilgan vazifa va
 *   to'lov to'sig'i — hammasi o'sha bayroqda jamlangan. Mijozda
 *   `lessonUnlocked` va `isOverdue` ni birlashtirib "o'z qoidamiz" ni
 *   yasash ikki manba yaratardi.
 *
 * ★ QAYTA TOPSHIRISH (`allowResubmit`) BU YERGA KIRMAYDI: o'quvchi ishni
 *   allaqachon topshirgan va unga ustozning izohi kelgan. «Vazifangiz
 *   kutyapti» degan gap bunday holatda YOLG'ON bo'lardi — kutayotgan
 *   narsa vazifa emas, o'quvchining tuzatishi.
 */
function untouched(items: StudentAssignmentDto[]): StudentAssignmentDto[] {
  return items.filter((item) => item.canSubmit && item.mySubmission === null)
}

export function pickGreeting(input: GreetingInput): GreetingMessage {
  const name = firstNameOf(input.fullName)

  /* ─────────────────────────────────────────────── 1. TANISHUV ───────── */
  /*
    IKKI SHART BIRGA: qurilmada belgi yo'q VA hali bitta ham dars
    o'tilmagan. Yolg'iz birinchisi yetmaydi — brauzer xotirasini tozalagan
    yoki telefonini almashtirgan eski o'quvchi ham "yangi" bo'lib
    ko'rinardi va unga tanishtiruv matni chiqardi.

    Davomat ma'lumoti kelmagan bo'lsa (`null`) tanishuv KO'RSATILMAYDI:
    noaniqlikda "siz yangisiz" deyishdan ko'ra oddiy salom aytish
    xavfsizroq.
  */
  /*
    🔴 MEHMON (audit, 2026-10-29): unda hali dars ham, vazifa ham yo'q —
       "darslaringiz shu yerda" degan gap yolg'on bo'lardi. Unga yagona
       qadam aytiladi: tarif tanlash.
  */
  if (input.audience === 'guest') {
    return {
      key: 'mehmon',
      text: addressed(
        name,
        'xush kelibsiz! Men Nuri. Tarifni tanlasangiz, darslar shu zahoti '
        + 'ochiladi — yo‘lda birga bo‘lamiz.',
      ),
    }
  }

  const noLessonsYet = input.attendance !== null && input.attendance.overall.total === 0
  if (!input.greetedBefore && noLessonsYet) {
    return {
      key: 'tanishuv',
      text: addressed(
        name,
        input.audience === 'self'
          // Mustaqil o'quvchida jonli dars va ustoz yo'q — o'z sur'atida.
          ? 'tanishib qo‘yaylik — men Nuri. Video darslar, vazifa va testlar '
            + 'shu yerda — o‘zingizga qulay vaqtda o‘qiysiz. Yo‘lda birga bo‘lamiz!'
          : 'tanishib qo‘yaylik — men Nuri. Darslaringiz, vazifalaringiz va natijalaringiz '
            + 'shu yerda. Yo‘lda birga bo‘lamiz!',
      ),
    }
  }

  /* ────────────────────────────────────────────────── 2. JONLI ───────── */
  if (input.liveSession !== null) {
    return {
      key: 'jonli',
      text: addressed(name, 'darsimiz allaqachon boshlandi! Sizni kutyapmiz, tezroq qo‘shiling.'),
    }
  }

  /* ────────────────────────────────────────────── 3. QOLDIRGAN ───────── */
  /*
    ★ "O'TGAN DARSGA KELMAGAN" NI QAYERDAN BILAMIZ: `AttendanceSummaryDto`
      da darslar RO'YXATI yo'q, lekin `streak` bor — u ketma-ket
      qatnashish seriyasi va BIRINCHI qoldirilgan darsda uziladi. Ya'ni
      "dars o'tilgan, lekin seriya nol" degani AYNAN "eng oxirgi darsga
      kelmagan" degani. Alohida so'rov ham, alohida endpoint ham kerak
      emas.

    ★ MATN AYBLAMAYDI. «Kelmadingiz» emas, «ko'rmadim» — bu loyiha egasi
      bergan namunadagi ohang va u ataylab: aybdor his qilgan o'quvchi
      qaytib kelmaydi, sog'ingan maskot esa qaytishga sabab beradi.
  */
  /*
    Bugungi dars IKKI holatda kerak bo'ladi (3 va 5), shuning uchun bir
    marta hisoblanadi: shart ikki joyda takrorlansa, biri o'zgarganda
    ikkinchisi jimgina orqada qolardi.
  */
  const todaySession = input.nextSession !== null && startsToday(input.nextSession, input.now)
    ? input.nextSession
    : null

  const attendance = input.attendance
  if (attendance !== null && attendance.overall.total > 0 && attendance.streak === 0) {
    return {
      key: 'qoldirgan',
      // Bugun darsi bo'lsa — taklif ANIQ vaqt bilan aytiladi, mavhum emas.
      text: todaySession !== null
        ? addressed(
          name,
          `sizni o‘tgan darsda ko‘rmadim, sog‘indim… Bugun soat ${formatTime(todaySession.scheduledStart)} da `
          + 'darsimiz bor — birga o‘qiymizmi?',
        )
        : addressed(name, 'sizni o‘tgan darsda ko‘rmadim, sog‘indim… Qaytganingizdan xursandman, birga davom etamiz!'),
    }
  }

  /* ───────────────────────────────────── 4-6. VAZIFA VA JADVAL ───────── */
  const pending = input.assignments !== null ? untouched(input.assignments) : []
  const overdue = pending.filter((item) => item.isOverdue)

  if (overdue.length > 0) {
    return {
      key: 'kechikkan',
      text: addressed(
        name,
        overdue.length === 1
          ? 'bitta vazifangiz muddatidan kechikibdi. Hechqisi yo‘q — bugun birga yopamiz.'
          : `${overdue.length} ta vazifangiz muddatidan kechikibdi. Hechqisi yo‘q — bittadan boshlaymiz.`,
      ),
    }
  }

  if (todaySession !== null) {
    return {
      key: 'bugun',
      text: addressed(
        name,
        `bugun soat ${formatTime(todaySession.scheduledStart)} da darsimiz bor. Tayyormisiz?`,
      ),
    }
  }

  if (pending.length > 0) {
    return {
      key: 'vazifa',
      text: addressed(
        name,
        pending.length === 1
          ? 'bitta vazifangiz sizni kutyapti. Bugun yopib qo‘yamizmi?'
          : `${pending.length} ta vazifangiz sizni kutyapti. Bugun bittasini yopamizmi?`,
      ),
    }
  }

  /* ─────────────────────────────────────────────────── 7. QARZ ───────── */
  /*
    ★ SUMMA AYTILADI, "qarzingiz bor" bilan cheklanilmaydi: o'quvchi buni
      uyda ota-onasiga yetkazadi va aniq raqamsiz gap foydasiz bo'lardi.
      Raqamning O'ZI o'quvchiga allaqachon ochiq (profil moliya bo'limi),
      ya'ni bu yerda YANGI ma'lumot oshkor bo'lmayapti.

    ★ AYBLASH YO'Q va TO'SIQ HAM YO'Q: bu shunchaki eslatma. Haqiqiy
      to'siqni (bloklash) server qo'yadi va o'z matnini o'zi beradi
      (`StudentRecordingsPage` dagi `detail`).
  */
  if (input.debt !== null && input.debt > 0) {
    return {
      key: 'qarz',
      text: addressed(
        name,
        // ★ "uyda eslatib qo'ysang" OLIB TASHLANDI (audit): o'quvchi bola deb
        //   faraz qilinardi, kattalar uchun g'alati edi.
        `to‘lov bo‘yicha ${formatSum(input.debt)} qarz turibdi. Profil bo‘limida batafsil ko‘rishingiz mumkin.`,
      ),
    }
  }

  /* ───────────────────────────────────────────────── 8. SERIYA ───────── */
  /*
    ★ CHEGARA 3: ikki dars — tasodif, uch dars — odat. Har qatnashuvni
      maqtash maqtovni arzonlashtirardi.
  */
  if (attendance !== null && attendance.streak >= 3) {
    return {
      key: 'seriya',
      text: addressed(
        name,
        `ketma-ket ${attendance.streak} darsda qatnashdingiz — zo‘r ketyapsiz! `
        + 'Shu ruhda davom etamiz.',
      ),
    }
  }

  /* ────────────────────────────────────────────────── 9. SALOM ───────── */
  /*
    ZAXIRA. Bu yerga IKKI yo'l bilan kelinadi: (a) hammasi joyida,
    (b) so'rovlarning hammasi uzilgan (internet yo'q). Ikkalasida ham
    ekran ISHLAYDI va foydalanuvchi hech qanday xato ko'rmaydi —
    salomlashuv ma'lumotga bog'liq bo'lmasligi kerak.
  */
  return {
    key: 'salom',
    text: addressed(name, 'siz bilan yana ko‘rishganimdan xursandman. Bugun nima o‘rganamiz?'),
  }
}

/**
 * Salomlashuv holati → maskot kayfiyati (2026-10-29, fonus-maskot).
 *
 * ★ GAP BILAN YUZ BIR XIL BO'LSIN: «sizni ko'rmadim» deyayotgan maskot
 *   kulib turmasin. Xavotirli holatlar `concerned` — xafa emas, "birga hal
 *   qilamiz" yuzi (`features/mascot/model/mood.ts` dagi qoida).
 */
const GREETING_MOOD: Record<GreetingKey, MascotMood> = {
  mehmon: 'encouraging',
  tanishuv: 'happy',
  jonli: 'thinking',
  qoldirgan: 'concerned',
  kechikkan: 'concerned',
  bugun: 'encouraging',
  vazifa: 'encouraging',
  qarz: 'encouraging',
  seriya: 'celebrate',
  salom: 'happy',
}

export function greetingMood(key: GreetingKey): MascotMood {
  return GREETING_MOOD[key]
}
