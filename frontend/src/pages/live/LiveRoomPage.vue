<script setup lang="ts">
import { useQuery } from '@tanstack/vue-query'
import { computed, onBeforeUnmount, onMounted, ref, useTemplateRef, watch } from 'vue'
import { onBeforeRouteLeave, useRoute, useRouter } from 'vue-router'

import { fetchSessionAttendance } from '@/entities/attendance'
import { fetchRecentMessages } from '@/entities/message'
import {
  endLiveSession,
  fetchLiveSession,
  muteParticipant,
  removeParticipant,
  reopenLiveSession,
  sessionTitle,
  startLiveSession,
} from '@/entities/session'
import type { ModerationAction } from '@/entities/session'
import { homeRouteFor } from '@/entities/user'
import { useAuthStore } from '@/features/auth/model/auth.store'
import { useBookBoard } from '@/features/book-share/model/useBookBoard'
import BookSharePanel from '@/features/book-share/ui/BookSharePanel.vue'
import { useBreakoutMonitor } from '@/features/breakout/model/useBreakoutMonitor'
import { useBreakouts } from '@/features/breakout/model/useBreakouts'
import BreakoutBanner from '@/features/breakout/ui/BreakoutBanner.vue'
import BreakoutPanel from '@/features/breakout/ui/BreakoutPanel.vue'
import ChatPanel from '@/features/chat/ui/ChatPanel.vue'
import { useLiveHub } from '@/features/live-hub/model/useLiveHub'
import { useLiveKitRoom } from '@/features/live-room/model/useLiveKitRoom'
import MediaControlBar from '@/features/live-room/ui/MediaControlBar.vue'
import VideoStage from '@/features/live-room/ui/VideoStage.vue'
import RecordingIndicator from '@/features/session-recording/ui/RecordingIndicator.vue'
import { toUserMessage } from '@/shared/api'
import { formatCountdown } from '@/shared/lib/datetime'
import { useBreakpoint } from '@/shared/lib/useBreakpoint'
import { useConfirm } from '@/shared/lib/useConfirm'
import { showToast } from '@/shared/lib/useToast'
import { AppIcon, BaseBadge, BaseButton } from '@/shared/ui'

/*
  🔴 JONLI DARS SAHNASI QORONG'I QOLADI.

  Ilova 2026-08-10 da yagona YORUG' temaga o'tdi, lekin video sahnasi bundan
  MUSTASNO. Uch sabab:
   1) ko'z charchaydi — kino qoidasi: video atrofi to'q bo'ladi;
   2) ekran ulashishda oq ramka video kontrastini "yeydi";
   3) hech bir jonli dars mahsuloti (Zoom, Meet, LiveKit) yorug' emas.

  ★ BU ROL TEMASI EMAS, SIRT TEMASI — atribut nomi ham boshqa
  (`data-surface`, `data-theme` EMAS), shuning uchun karkas qo'ygan
  `data-theme` bilan to'qnashmaydi va uni saqlab-tiklash kerak emas
  (ilgari shunday qilinardi, chunki xona `teacher` temasini o'zlashtirardi).
  `style.css` da `[data-surface='stage']` ostida `ink-*`, `slate-*` va
  semantik shkalalar to'q sirt uchun qayta belgilanadi; aksent indigo qoladi.

  ★ ATRIBUT `<html>` GA QO'YILADI, sahifa ildiz `<div>` iga EMAS.
  Sabab — `DAVOM_ETTIRISH.md` 6-bo'lim, 9-tuzoq: yozuv boshqaruvi
  ning xato toasti `<Teleport to="body">` bilan chiziladi va sahifa
  daraxtidan TASHQARIDA turadi; `<div>` da bo'lganda u to'q sahna ustida
  YORUG' tema tokenlarida chiqardi. `<html>` da bo'lganda `<body>` fonining
  o'zi ham to'q bo'ladi — iPhone'dagi overscroll oq chaqnab ketmaydi.

  Bir vaqtda faqat BITTA jonli xona mount bo'ladi (marshrut daraxti shunday),
  shuning uchun mount'da qo'yib unmount'da olib tashlash yetarli.
*/
const STAGE_THEME_COLOR = '#0f1115'
let previousThemeColor: string | null = null

onMounted(() => {
  document.documentElement.dataset['surface'] = 'stage'

  /*
    Mobil brauzer manzil paneli ham to'q bo'ladi. Karkaslar chiqishda
    `theme-color` ni YORUG' qiymatga tiklaydi (`#f4f6fb`), ya'ni bu qator
    bo'lmasa telefon ekranining yuqori chizig'i oq bo'lib, to'q xona
    "qirqilgan" ko'rinardi.
  */
  const meta = document.querySelector<HTMLMetaElement>('meta[name="theme-color"]')
  if (meta !== null) {
    previousThemeColor = meta.content
    meta.content = STAGE_THEME_COLOR
  }
})

onBeforeUnmount(() => {
  delete document.documentElement.dataset['surface']
  const meta = document.querySelector<HTMLMetaElement>('meta[name="theme-color"]')
  if (meta !== null && previousThemeColor !== null) meta.content = previousThemeColor
})

const route = useRoute()
const router = useRouter()
const auth = useAuthStore()

const rawSessionId = route.params['sessionId']
const sessionId = Number(Array.isArray(rawSessionId) ? rawSessionId[0] : rawSessionId)
const isValidSession = Number.isInteger(sessionId) && sessionId > 0

/* ------------------------------ sessiya ma'lumoti ------------------------- */

const sessionQuery = useQuery({
  queryKey: ['live-session', sessionId],
  queryFn: ({ signal }) => fetchLiveSession(sessionId, { signal }),
  enabled: isValidSession,
  staleTime: 15_000,
  // Dars hali boshlanmagan bo'lsa holat vaqti-vaqti bilan qayta so'raladi —
  // `SessionStarted` hub xabari yetib kelmasa ham (hub qayta ulanayotgan
  // payt) kutayotgan o'quvchi darsga o'zi ulanadi.
  refetchInterval: (query) => (query.state.data?.status === 'Scheduled' ? 20_000 : false),
})

/* --------------------------------- video ---------------------------------- */

const media = useLiveKitRoom(sessionId)
const {
  status: mediaStatus,
  tiles,
  isHost,
  endsAt: mediaEndsAt,
  isMicOn,
  isCameraOn,
  isScreenSharing,
  micPending,
  cameraPending,
  screenPending,
  audioBlocked,
  localQuality,
  linkWarning,
  mediaError,
  connectionError: mediaConnectionError,
  moderationNotice,
  dismissModerationNotice,
  isCanvasSharing,
  canvasSharePending,
  shareCanvas,
  stopCanvasShare,
  connect: connectMedia,
  switchRoom,
  currentRoomKey,
  leave: leaveMedia,
  noteExit,
  toggleMic,
  toggleCamera,
  toggleScreenShare,
  enableAudio,
  dismissMediaError,
  dismissLinkWarning,
} = media

/* ------------------------------- chat / hub -------------------------------- */

const hub = useLiveHub({
  sessionId,
  onSessionEnded: () => {
    // Dars yakunlandi — videodan ham darhol uzilamiz.
    void leaveMedia()
  },
  // Holat yangilanadi; videoga ulanishni pastdagi `watch` qiladi (bitta joyda).
  onSessionStarted: (resumed) => {
    void sessionQuery.refetch()
    // Dars qayta ochildi — holat "Live" dan "Live" ga o'tadi, ya'ni pastdagi
    // `watch` ishlamaydi; video shu yerda qayta ulanadi.
    if (resumed) void connectMedia()
  },
  onBreakoutsChanged: () => {
    void breakouts.refresh()
  },
})
const {
  status: chatStatus,
  messages,
  participants,
  participantCount,
  raisedHands,
  roleByUserId,
  sessionEnded,
  notice: chatNotice,
  cooldownRemainingMs,
  canSend,
  isHidden,
  isSending,
  handRaised,
  sendMessage,
  raiseHand,
  seedMessages,
  start: startHub,
  retry: retryHub,
  dismissNotice,
} = hub

/* --------------------------------- holat ---------------------------------- */

/*
  YOTIQ TELEFON — SHU EKRANNING ENG OG'IR HOLATI.

  Tik holatda balandlik 700–900px: yuqori panel, holat chiziqlari, video va
  boshqaruv paneli bemalol joylashadi. Telefon YOTIQ tutilganda balandlik
  ~390px ga tushadi, lekin bu qatlamlarning hammasi joyida qoladi — video
  100px ga siqilib, dars ko'rib bo'lmaydigan holga keladi.

  ★ `isShortLandscape` = `(orientation: landscape) and (max-height: 500px)`,
  ya'ni FAQAT telefon. iPad yotiq holatda 768–1024px balandlikda bo'ladi va
  bu shartga TUSHMAYDI — planshet siqilgan chrome olmaydi.

  ★ CSS media query bilan qilib bo'lmasdi: `style.css` ga `@custom-variant`
  qo'shish kerak edi, u esa bu vazifa doirasidan tashqarida. `useBreakpoint`
  `matchMedia` ustida ishlaydi va boshlang'ich qiymatni mount'dan OLDIN
  o'qiydi — birinchi kadrda "sakrash" bo'lmaydi.

  `isDesktop` esa suhbat/ishtirokchilar paneli doimiy ustun bo'ladimi yoki
  suzuvchi varaqami — shuni hal qiladi (pastdagi `chatFloating`).
*/
const { isDesktop, isShortLandscape } = useBreakpoint()

const chatOpen = ref(false)
const chatUnread = ref(0)

/**
 * Panelning faol tabi — ILDIZDA saqlanadi, `ChatPanel` ichida emas.
 *
 * NIMA UCHUN KO'CHIRILDI: yuqori paneldagi ishtirokchilar soni endi
 * BOSILADI va to'g'ridan-to'g'ri "Ishtirokchilar" tabini ochadi. Holat
 * bolada qolganda ota komponent uni almashtira olmasdi va ustoz ro'yxatga
 * ikki bosishda (avval panel, keyin tab) yetardi — jonli darsda bu ortiqcha.
 */
const chatTab = ref<'chat' | 'people'>('chat')

/**
 * Hozir to'liq ekrandami. `chatFloating` (yuqorida emas, pastda hisoblanadi)
 * shu qiymatga tayangani uchun e'lon SHU YERDA turadi — aks holda
 * "e'londan oldin ishlatish" bo'lardi.
 */
const isFullscreen = ref(false)

const actionBusy = ref(false)
const actionError = ref<string | null>(null)
const nowMs = ref(Date.now())
let clockTimer: number | null = null

// Darsdan chiqqanda qayerga qaytish ROLGA bog'liq: o'quvchi "Darslarim" ga,
// ustoz "Guruhlarim" ga, o'quv bo'limi esa boshqaruv paneliga.
const homeRoute = computed(() => homeRouteFor(auth.role))

const session = computed(() => sessionQuery.data.value ?? null)
const headerTitle = computed(() => {
  const current = session.value
  return current !== null ? sessionTitle(current) : 'Jonli dars'
})
const groupName = computed(() => session.value?.groupName ?? '')
const isLive = computed(() => session.value?.status === 'Live')

/*
  ★ ERTA KIRGAN O'QUVCHI USTOZNI KUTADI (2026-10-22).
  "Kirish" tugmasi darsdan 15 daqiqa oldin ochiladi, server esa o'quvchiga
  video tokenini faqat dars JONLI bo'lganda beradi (409). Ilgari 409 yakuniy
  xato hisoblanar va o'quvchi qizil xato bilan qolib ketardi — dars
  boshlangach ham "Qayta urinish" ni o'zi bosmaguncha videosiz edi.
  Endi u kutish holatini ko'radi va dars boshlanishi bilan avtomatik ulanadi.
*/
const waitingForStart = computed(
  () => session.value?.status === 'Scheduled' && session.value.isHost !== true && !isHost.value,
)

watch(
  () => session.value?.status,
  (status, previous) => {
    if (status !== 'Live' || (previous !== 'Scheduled' && previous !== 'Ended')) return
    if (mediaStatus.value === 'failed' || mediaStatus.value === 'idle' || mediaStatus.value === 'disconnected') {
      void connectMedia()
    }
  },
)
const canManageSession = computed(() => session.value?.isHost === true || isHost.value)

/*
  ★ DARSGA KIRMAGANLAR (2026-10-23): ustoz ro'yxatda faqat xonadagilarni
  emas, guruhning QOLGAN a'zolarini ham ko'radi. Manba — davomat varag'i
  (guruhning faol a'zolari); hozir xonada bo'lmaganlar "Kirmagan" bo'lib
  chiqadi. Ro'yxat kam o'zgaradi, shuning uchun daqiqada bir yangilanadi.
*/
const rosterQuery = useQuery({
  queryKey: ['live-session-roster', sessionId],
  queryFn: ({ signal }) => fetchSessionAttendance(sessionId, { signal }),
  enabled: computed(() => isValidSession && canManageSession.value),
  staleTime: 60_000,
  refetchInterval: 60_000,
})

/*
  ★ ICHKI GURUHLAR (2026-10-23). O'quvchini qaysi xonaga ulashni server
  aytadi (`useBreakouts`); ustoz esa guruhlarga o'zi kirib-chiqadi va har
  guruhda kim gapirayotganini ko'rinmas tinglovchi ulanishlari orqali
  ko'radi (`useBreakoutMonitor`).
*/
const breakouts = useBreakouts(sessionId, { switchRoom, currentRoomKey }, isLive)
const breakoutState = breakouts.state
const breakoutsPanelOpen = ref(false)
const canManageBreakouts = computed(() => breakoutState.value?.canManage === true && isLive.value)
const breakoutRoomNumbers = computed(() =>
  breakouts.active.value ? (breakoutState.value?.rooms ?? []).map((room) => room.number) : [],
)
const breakoutMonitor = useBreakoutMonitor(sessionId, breakoutRoomNumbers, canManageBreakouts)
const breakoutHelpCount = computed(
  () => (breakoutState.value?.rooms ?? []).filter((room) => room.helpRequested).length,
)
/*
  🔴 USTOZLAR DARSIDA "GURUHLARGA BO'LISH" O'CHIQ TURARDI (2026-12-01).
  "Demo dars" (ustozlar guruhi)da tinglovchilar ustoz va kuratorlar — ularning
  roli `Student` emas, shuning uchun son 0 chiqib tugma bosilmasdi. Server
  (`BreakoutService.IsParticipant`) ustozlar darsida guruh a'zolarini bo'ladi;
  bu yerda ham hostdan boshqa ustoz/kuratorlar sanaladi. Aniq ro'yxatni server
  tekshiradi.
*/
const onlineStudentCount = computed(() =>
  session.value?.isStaffLesson === true
    ? participants.value.filter(
      (entry) =>
        entry.userId !== auth.userId && (entry.role === 'Teacher' || entry.role === 'Assistant'),
    ).length
    : participants.value.filter((entry) => entry.role === 'Student').length,
)
const showStudentBreakoutBanner = computed(
  () => breakouts.active.value && breakoutState.value !== null && !breakoutState.value.canManage && isStudent.value,
)

const absentMembers = computed(() => {
  const rows = rosterQuery.data.value?.rows ?? []
  const present = new Set(participants.value.map((entry) => entry.userId))
  return rows
    .filter((row) => !present.has(row.studentId))
    .map((row) => ({
      userId: row.studentId,
      displayName: row.studentName ?? `#${row.studentId}`,
      leftEarly: row.firstJoinAt !== null,
      isExcused: row.isExcused,
    }))
})

/*
  QO'L KO'TARISH — FAQAT O'QUVCHIDA (R1; loyiha egasi: "livechatda teacher
  is not needed to raise hand").

  ★ QAMROV: "bu darsning ustozimi?" EMAS, "o'quvchimi?" — ya'ni tugma
  o'quv bo'limi/administrator kuzatuvchisida ham chiqmaydi. Qo'l ko'tarish
  so'z SO'RASH signali va u XODIMGA qaratilgan; xodimning o'zi uni kimga
  ko'taradi? Bundan tashqari uning qo'li hamma ko'radigan "Qo'l ko'targanlar"
  ro'yxatiga tushib, ustozni chalg'itadigan shovqin bo'lardi.

  🔴 NIMA UCHUN `isHost` EMAS (ekran ulashishdagi naqshdan ATAYLAB farq):
   1) `isHost` — LiveKit qo'shilish javobidan keladi va ulanish tugagunicha
      `false` (`useLiveKitRoom.ts:162,575`). Unga bog'lansa ustoz tugmani
      bir necha soniya KO'RIB turardi va u keyin g'oyib bo'lardi — aynan
      olib tashlanayotgan narsa ko'z oldida miltillardi.
   2) Server bu chaqiruvni ROL da'vosi bo'yicha rad etadi (hub'da har
      chaqiruvda bazaga borish yo'q — `LiveClassHub` 5-qarori). Ikki qatlam
      turli mezonga tayansa, ular kelishmagan holatda tugma ko'rinib turib
      server xato qaytarardi.
*/
const isStudent = computed(
  () =>
    auth.role === 'Student' ||
    // Ustozlar darsida tinglovchi ustoz/kurator o'quvchi o'rnida (2026-11-30) —
    // server ham shu qoida bilan qo'l ko'tarishga ruxsat beradi (`LiveClassHub`).
    (session.value?.isStaffLesson === true &&
      session.value.isHost !== true &&
      (auth.role === 'Teacher' || auth.role === 'Assistant')),
)

/*
  USTOZ TUGMALARI — ISHTIROKCHINING MIKROFON/KAMERASINI O'CHIRISH (2026-09-09).

  ★ `canManageSession` — darsni boshlay/yakunlay oladigan odam (host yoki
  o'quv bo'limi/admin). Server ham AYNI qoida bilan tekshiradi
  (`LiveSessionService.MuteParticipantAsync`), ya'ni tugma ko'ringan
  joyda so'rov rad etilmaydi.

  ★ HAR NISHON UCHUN ALOHIDA KUTISH: ustoz ikki o'quvchini ketma-ket
  o'chirsa, birinchisining spinneri ikkinchisiga tegmasin. Kalit —
  `${userId}:${source}`, `VideoStage` shu kalit bo'yicha o'qiydi.

  ★ MUVAFFAQIYATDA TOAST YO'Q: natija SAHNADA ko'rinadi — o'quvchi
  katagidagi mikrofon belgisi qizarib, kamerasi avatarga aylanadi
  (LiveKit `TrackMuted` hodisasi orqali). Ikkinchi xabar shovqin.
  Xato esa toast bilan — 409 "o'quvchi xonada emas" kabi.
*/
const moderating = ref<Set<string>>(new Set())

async function handleModerate(userId: number, action: ModerationAction): Promise<void> {
  const key = `${userId}:${action}`
  if (moderating.value.has(key)) return

  /*
    ★ DARSDAN CHIQARISH (2026-10-31) — qaytarib bo'lmaydigan amal (shu dars
    davomida o'quvchi qayta kira olmaydi), shuning uchun TASDIQ so'raladi.
    Mute esa bir bosishda qoladi: u zararsiz va o'quvchi o'zi qayta yoqadi.
  */
  if (action === 'Remove') {
    const name = participants.value.find((entry) => entry.userId === userId)?.displayName ?? 'O‘quvchi'
    const ok = await confirm({
      title: 'Darsdan chiqarish',
      message: `${name} jonli darsdan chiqariladi va shu dars davomida qayta kira olmaydi.`,
      confirmLabel: 'Chiqarish',
      tone: 'danger',
    })
    if (!ok) return
  }

  // `Set` ni ALMASHTIRAMIZ (mutatsiya emas): `VideoStage` prop'i
  // `ReadonlySet` va Vue chuqur kuzatuvni faqat yangi obyektda sezadi.
  moderating.value = new Set(moderating.value).add(key)
  try {
    if (action === 'Remove') await removeParticipant(sessionId, userId)
    else await muteParticipant(sessionId, userId, action)
  } catch (error) {
    showToast(toUserMessage(error), 'error')
  } finally {
    const next = new Set(moderating.value)
    next.delete(key)
    moderating.value = next
  }
}

/**
 * Kim "host" (ustoz) ekanini LiveKit o'zi aytmaydi — `LiveSessionDto` da ham
 * `HostId` yo'q. Shu sababli presence ma'lumotidan foydalanamiz: SPEC 7 bo'yicha
 * LiveKit `identity` = `userId`, presence esa har bir `userId` uchun rolni beradi.
 */
const hostUserId = computed<number | null>(() => {
  const list = participants.value
  const teacher = list.find((entry) => entry.role === 'Teacher')
  if (teacher !== undefined) return teacher.userId
  const assistant = list.find((entry) => entry.role === 'Assistant')
  if (assistant !== undefined) return assistant.userId

  /*
    🔴 ILGARI BU YERDA `isHost.value ? auth.userId : null` TURARDI —
    ya'ni xonada ustoz topilmasa "host — bu men" deb hisoblanardi.

    Oqibati (2026-09-01 jonli sinovida ko'rildi): ikki administrator
    kirganda ro'yxatda na `Teacher`, na `Assistant` bor edi, shuning
    uchun `hostUserId` KIRGAN ODAMNING O'ZINIKI bo'lib qolardi va
    `VideoStage` asosiy sahnaga uning O'Z KAMERASINI qo'yardi. Ya'ni
    odam qarshi tarafni emas, o'zini ko'rib turardi.

    ★ `null` TO'G'RI JAVOB: "ustoz kim ekani noma'lum". `VideoStage`
    bu holatda uzoqdagi birinchi videoga o'tadi — bu aynan kerakli
    xatti-harakat. "Men hostman" degan ma'lumot bu yerda umuman
    kerak emas: u ekran ulashish tugmasi uchun alohida ishlatiladi.
  */
  return null
})

const endsAtIso = computed(() => mediaEndsAt.value ?? session.value?.endsAt ?? null)
const remainingMs = computed<number | null>(() => {
  if (endsAtIso.value === null) return null
  const target = new Date(endsAtIso.value).getTime()
  if (Number.isNaN(target)) return null
  return target - nowMs.value
})
const countdown = computed(() => {
  const remaining = remainingMs.value
  return remaining !== null && remaining > 0 ? formatCountdown(remaining) : null
})
/*
  ★ VAQT TUGAGACH HISOBLAGICH YO'QOLMAYDI (2026-10-23): ilgari vaqt
  tugashi bilan u jimgina g'oyib bo'lardi, dars esa jonli davom etardi —
  ustoz va o'quvchilar "vaqt qayerga ketdi" deb qolardi. Endi dars jonli
  ekan, qancha vaqt oshib ketgani qizil rangda ko'rinadi.
*/
const overtime = computed(() => {
  const remaining = remainingMs.value
  return isLive.value && remaining !== null && remaining <= 0 ? formatCountdown(-remaining) : null
})
const isEndingSoon = computed(() => {
  const remaining = remainingMs.value
  return remaining !== null && remaining > 0 && remaining < 5 * 60_000
})

/** Yuqoridagi ogohlantirish chizig'i: video yoki chat aloqasi muammoli bo'lsa. */
type BannerTone = 'info' | 'warn' | 'error'
const banner = computed<{ tone: BannerTone; text: string } | null>(() => {
  if (sessionEnded.value) return null
  if (waitingForStart.value && mediaStatus.value !== 'connected') {
    return { tone: 'info', text: 'Ustoz darsni hali boshlamadi — dars boshlanishi bilan avtomatik ulanasiz.' }
  }
  if (mediaStatus.value === 'reconnecting' || chatStatus.value === 'reconnecting') {
    return { tone: 'warn', text: 'Aloqa uzildi — qayta ulanmoqda…' }
  }
  /*
    `mediaStatus === 'disconnected'` HAM xato deb hisoblanadi.
    Ilgari faqat `failed` tekshirilardi — ya'ni ulanish o'rnatilgandan KEYIN
    uzilsa, yuqorida hech qanday chiziq chiqmasdi va "Qayta urinish" tugmasi
    ham ko'rinmasdi. Video jimgina yo'qolardi.
  */
  if (
    mediaStatus.value === 'failed' ||
    mediaStatus.value === 'disconnected' ||
    chatStatus.value === 'disconnected'
  ) {
    return {
      tone: 'error',
      text: mediaConnectionError.value ?? 'Serverga ulanib bo‘lmadi. Internet aloqangizni tekshiring.',
    }
  }
  if (mediaStatus.value === 'loading' || mediaStatus.value === 'connecting' || chatStatus.value === 'connecting') {
    return { tone: 'info', text: 'Darsga ulanmoqda…' }
  }
  return null
})

const BANNER_CLASS: Record<BannerTone, string> = {
  info: 'bg-brand-500/15 text-brand-200 border-brand-500/25',
  warn: 'bg-amber-500/15 text-amber-200 border-amber-500/25',
  error: 'bg-rose-500/15 text-rose-200 border-rose-500/25',
}

/*
  BESHTA CHIZIQ BIR VAQTDA CHIQISHI MUMKIN (aloqa, ovoz blokka tushgan,
  zaif internet, media xatosi, amal xatosi) — ular bir-birini istisno
  qilmaydi. Har biri
  ~30px: 390px balandlikdagi yotiq telefonda bu videodan qolgan joyni ham
  yeb qo'yardi.

  ★ HECH BIRI YASHIRILMAYDI. Xato matni — foydalanuvchi uchun yagona
  ma'lumot manbai; uni "joy yetmadi" deb olib tashlash jimgina ishlamaslik
  bo'lardi. Buning o'rniga ikki bosqichli DEGRADATSIYA:
   1) chiziqlar ko'paygan sari ichki bo'shliq qisqaradi;
   2) umumiy balandlik `max-h` bilan cheklanadi va o'rov skroll bo'ladi —
      ya'ni matn baribir o'qiladi, lekin video "bosib" qolmaydi.
*/
const noticeCount = computed(
  () =>
    (banner.value !== null ? 1 : 0) +
    (audioBlocked.value ? 1 : 0) +
    (linkWarning.value !== null ? 1 : 0) +
    (mediaError.value !== null ? 1 : 0) +
    (moderationNotice.value !== null ? 1 : 0) +
    (actionError.value !== null ? 1 : 0),
)

/** Chiziqning ichki bo'shlig'i — soniga va yo'nalishga qarab siqiladi. */
const noticeRowClass = computed(() => {
  if (isShortLandscape.value || noticeCount.value >= 3) return 'px-3 py-0.5'
  if (noticeCount.value === 2) return 'px-4 py-1'
  return 'px-4 py-1.5'
})

/*
  Xavfsiz zona (T3). Ildiz `h-dvh` — ya'ni oyna balandligiga TENG, iPhone'ning
  pastki "home indicator" chizig'i esa oynaning ICHIDA. Shu sababli boshqaruv
  paneli o'sha chiziq ostida qolib, "chiqish" tugmasini bosish qiyin edi.

  ★ Chap/o'ng inset ham qo'shildi: yotiq holatda "notch" YON tomonda bo'ladi
  va videoni qirqardi. Tik holatda bu qiymatlar 0 — hech narsa o'zgarmaydi.
  ★ Inline `style`, Tailwind klassi emas: `env()` ni utility'ga chiqarish
  uchun `style.css` ga tegish kerak bo'lardi (ilovadagi mavjud naqsh ham
  shunday — `StudentTabBar`, `BaseModal`).
*/
const rootSafeAreaStyle = {
  paddingBottom: 'env(safe-area-inset-bottom, 0px)',
  paddingLeft: 'env(safe-area-inset-left, 0px)',
  paddingRight: 'env(safe-area-inset-right, 0px)',
} as const

/*
  ════════════════════════════════════════════════════════════════════════
  PANEL SUZUVCHIMI YOKI DOIMIY USTUNMI — BITTA QAROR, BITTA JOYDA
  ════════════════════════════════════════════════════════════════════════

  🔴 ILGARI BU QAROR CSS'DA EDI (`hidden` + `lg:flex` + `lg:static`) va
    to'liq ekran holatini BILMASDI. Oqibati: to'liq ekranda katta ekranli
    ustoz uchun panel ham ko'rinmasdi (u to'liq ekran daraxtidan tashqarida),
    uni ochadigan tugma ham yo'q edi (`lg:hidden`) — ya'ni ishtirokchilar
    ro'yxatiga yo'l UMUMAN yo'q edi.

  ★ ENDI QOIDA: panel DOIMIY USTUN bo'ladi faqat katta ekranda VA to'liq
    ekran bo'lmaganda. Qolgan hamma holatda — suzuvchi varaqa:
      • telefon/planshet (avvalgidek);
      • to'liq ekran (yangi) — bu yerda ustun bo'lishi mumkin emas, aks
        holda to'liq ekranning butun ma'nosi (katta video) yo'qoladi.

  ★ Bitta manba: bu qiymatdan HAM panel ko'rinishi, HAM boshqaruv
    panelidagi tugma (`canOpenChat`) kelib chiqadi — ular hech qachon
    ajralib qolmaydi.
*/
const chatFloating = computed(() => !isDesktop.value || isFullscreen.value)

/*
  Chat varaqasi `fixed` bo'lganda ildizning padding'i unga TA'SIR QILMAYDI
  (fixed element viewport'ga nisbatan joylashadi) — shuning uchun xabar
  yozish maydoni yana home indicator ostida qolardi. Doimiy ustunda esa
  panel ildiz ichida, ya'ni inset ikki marta qo'shilmasligi kerak.
*/
const chatSheetStyle = computed(() =>
  chatFloating.value ? { paddingBottom: 'env(safe-area-inset-bottom, 0px)' } : undefined,
)

/* -------------------------------- amallar ---------------------------------- */

const confirm = useConfirm()

/*
  ════════════════════════════════════════════════════════════════════════
  DARSDAN BIR BOSISHDA CHIQIB KETIB BO'LMAYDI (2026-09-16)
  ════════════════════════════════════════════════════════════════════════

  🔴 O'LCHOV (2026-09-15 kechasi, 7 dars, 82 foydalanuvchi): bitta
     ishtirokchi darsga o'rtacha 3.2 marta ulangan (max 21), `page-closed`
     305 marta yozilgan va ulardan atigi 79 tasi "Chiqish" tugmasi orqali.
     Har qaytish — LiveKit uchun to'liq qayta kirish, o'quvchi uchun esa
     o'chib qolgan mikrofon.

  ★ Telegram Mini App'da bu sahifada "orqaga" tugmasi KO'RINADI
    (`telegram-shell.ts`: `live-room` ildiz marshrutlar ro'yxatida emas),
    va Android'da tizim "orqaga" imorasi ham o'shanga ulanadi. Ya'ni dars
    o'rtasida tasodifiy bitta imo — darsdan chiqish.

  ★ NEGA TASDIQ, NEGA TUGMANI YASHIRISH EMAS: tugmani yashirsak, o'quvchi
    darsdan chiqishning boshqa yo'lini qidiradi va "orqaga" Telegram'ning
    o'z oynasini yopishga o'tib ketardi. Tasdiq esa NIYATNI so'raydi —
    ataylab chiqqan o'quvchiga xalaqit bermaydi, tasodifiy imoni esa
    to'xtatadi.

  ★ Sabab `noteExit` orqali `page-closed` hodisasiga yoziladi — qolgan
    "unknown" holatlar ertangi logda ochiq ko'rinsin.
*/

/** "Chiqish" tugmasi va tasdiqlangan chiqish — qayta so'ralmaydi. */
let leavingOnPurpose = false

/**
 * Dars hali ketayotganda chiqish tasdiq talab qiladi.
 *
 * ⚠️ `sessionEnded` ALOHIDA tekshiriladi: ustoz darsni yakunlaganda
 *    `leaveMedia()` ASINXRON ishlaydi, ya'ni bir necha kadr davomida holat
 *    hali `connected` bo'lib turadi. Usiz dars tugagandan keyin "Darslarim
 *    ro'yxatiga" bosgan o'quvchiga keraksiz tasdiq oynasi chiqardi.
 */
const liveNow = computed(
  () => !sessionEnded.value
    && (mediaStatus.value === 'connected'
      || mediaStatus.value === 'reconnecting'
      || mediaStatus.value === 'connecting'),
)

async function handleLeave(): Promise<void> {
  leavingOnPurpose = true
  await leaveMedia()
  await router.push({ name: homeRoute.value })
}

onBeforeRouteLeave(async (to) => {
  const reason = `navigate:${String(to.name ?? to.path)}`

  // Tugma orqali yoki dars ketmayotganda — to'siqsiz o'tkazamiz.
  if (leavingOnPurpose || !liveNow.value) {
    noteExit(reason)
    return true
  }

  const ok = await confirm({
    title: 'Darsdan chiqasizmi?',
    message: 'Dars hali davom etmoqda. Chiqsangiz ovoz va video uziladi.',
    confirmLabel: 'Chiqish',
    cancelLabel: 'Darsda qolaman',
    tone: 'danger',
  })

  // Bekor qilindi — sahifa o'z joyida qoladi va sabab ham YOZILMAYDI
  // (`noteExit` birinchi qiymatni saqlaydi, bekor qilingan urinish esa
  //  keyingi haqiqiy chiqishning sababini bo'yab yuborardi).
  if (!ok) return false

  leavingOnPurpose = true
  noteExit(reason)
  await leaveMedia()
  return true
})

/*
  KITOB TAXTASI (2026-09-09, loyiha egasi: "mobileda ustozlar ekran share
  qilish imkoniyati yo'qligi sababli qiynalishyapti" + "yozib chizib,
  belgilab tushuntiradigan funksionalliklari ham bo'lsa").

  Taxta (`useBookBoard`) SAHIFA darajasida yashaydi, panel emas: panel
  yopilganda ulashuv davom etadi va ustoz o'z sahnasida "Ekran" katagida
  natijani ko'rib turadi. Panel — faqat boshqaruv oynasi.
*/
const board = useBookBoard()
const bookPanelOpen = ref(false)

function handleToggleBook(): void {
  bookPanelOpen.value = true
}

async function startBookShare(): Promise<void> {
  await shareCanvas(board.canvas)
  // Ulashuv boshlangach panel YIG'ILADI: ustoz o'quvchilarni ko'rsin.
  // Varaqlash/chizish uchun «Kitob» tugmasi bilan qayta ochadi.
  if (isCanvasSharing.value) bookPanelOpen.value = false
}

async function stopBookShare(): Promise<void> {
  await stopCanvasShare()
}

onBeforeUnmount(() => {
  board.dispose()
})

async function handleToggleHand(): Promise<void> {
  await raiseHand(!handRaised.value)
}

async function runSessionAction(action: () => Promise<unknown>): Promise<void> {
  if (actionBusy.value) return
  actionBusy.value = true
  actionError.value = null
  try {
    await action()
    await sessionQuery.refetch()
  } catch (error) {
    actionError.value = toUserMessage(error)
  } finally {
    actionBusy.value = false
  }
}

function handleStartSession(): void {
  void runSessionAction(() => startLiveSession(sessionId))
}

/* ==========================================================================
   YAKUNLANGAN DARS VA QAYTA OCHISH (2026-12-01)
   ==========================================================================

   30-noyabr: metodist telefonda darsni boshlab, 9 soniyadan keyin xato
   "Yakunlash" ni bosdi, keyin yakunlangan xonaga qayta kirib bo'sh xonada
   kutib qoldi. Endi:
     • sahifa ochilganda dars YAKUNLANGAN bo'lsa — darhol "Dars yakunlandi"
       oynasi (hub xabarini kutmasdan);
     • host 5 daqiqa ichida "Darsni qayta ochish" ni bosadi. */

const endedView = computed(() => sessionEnded.value || session.value?.status === 'Ended')

const reopenLeftMs = computed(() => {
  const until = session.value?.reopenableUntil
  if (until === null || until === undefined || session.value?.isHost !== true) return 0
  return Math.max(0, Date.parse(until) - nowMs.value)
})

const reopenLeftText = computed(() => {
  const total = Math.ceil(reopenLeftMs.value / 1000)
  return `${Math.floor(total / 60)}:${String(total % 60).padStart(2, '0')}`
})

async function handleReopenSession(): Promise<void> {
  await runSessionAction(() => reopenLiveSession(sessionId))
  if (session.value?.status !== 'Live') return
  sessionEnded.value = false
  void connectMedia()
  void retryHub()
}

/**
 * R4 — DARSNI YAKUNLASH TASDIQLANADI (bir bosishlik, qaytarib bo'lmaydi).
 *
 * ★ NEGA AYNAN BU TUGMA `danger`, "Darsni boshlash" esa tasdiqsiz:
 * boshlash — QAYTARILADIGAN amal (xato bosilsa darhol yakunlanadi va hech
 * kim zarar ko'rmaydi), yakunlash esa uch narsani BIR VAQTDA va qaytarib
 * bo'lmaydigan qilib bajaradi: davomat yopiladi, yozuv to'xtaydi, xonadagi
 * HAMMA uziladi. Tugma "Yakunlash" yozuvi bilan yozuv indikatori
 * yonida turadi va telefonda ikkalasi ham qisqargan holatda ("Stop") —
 * xato bosish real ehtimol.
 *
 * ★ ISHTIROKCHILAR SONI `details` DA: "hozir 14 kishi bor" degan raqam
 * "dars tugadimi yoki men adashdimmi?" savoliga tugmani bosmasdan javob
 * beradi. Reja B2: yon ta'siri katta amalda RAQAM ko'rsatilsin.
 */
async function handleEndSession(): Promise<void> {
  if (actionBusy.value) return

  const ok = await confirm({
    title: 'Darsni yakunlash',
    message: `“${headerTitle.value}” yakunlanadi va xonadagi hamma darhol uziladi.`,
    confirmLabel: 'Yakunlash',
    tone: 'danger',
    details: [
      `Hozir xonada ${participantCount.value} ishtirokchi bor — hammasi chiqariladi.`,
      'Davomat yopiladi: shu ondan keyin kirgan o‘quvchi hisobga olinmaydi.',
      'Yozuv ketayotgan bo‘lsa to‘xtaydi va shu joyda yopiladi.',
    ],
  })
  if (!ok) return

  void runSessionAction(() => endLiveSession(sessionId))
}

function handleRetry(): void {
  void connectMedia()
  void retryHub()
}

function openChat(): void {
  chatTab.value = 'chat'
  chatOpen.value = true
  chatUnread.value = 0
}

/**
 * Ishtirokchilar ro'yxatini BIR bosishda ochadi (yuqori paneldagi son).
 *
 * ★ `chatUnread` ATAYLAB NOLLANMAYDI: odam suhbatni emas, ro'yxatni ochdi —
 * o'qilmagan xabarlar o'qilgan bo'lib qolmasligi kerak.
 * ★ Doimiy ustun holatida ham ishlaydi: `chatOpen` u yerda e'tiborsiz,
 * tab esa baribir almashadi.
 */
function openPeople(): void {
  chatTab.value = 'people'
  chatOpen.value = true
}

/* ------------------------------ to'liq ekran ------------------------------ */

/*
  ════════════════════════════════════════════════════════════════════════
  TO'LIQ EKRAN (2026-09-01) — loyiha egasi talabi: "student teacherning
  ekranini full screenda ko'ra olishi kerak".
  ════════════════════════════════════════════════════════════════════════

  🔴 QAMROV 2026-09-03 DA BUTUN SAHIFAGA KENGAYTIRILDI. Ilgari bu yerda
    faqat `<main>` (video + boshqaruv paneli) turardi va sabab shunday
    yozilgan edi: *"butun sahifa — chat o'ng ustunda joy egallab turardi
    va video deyarli kattalashmasdi"*. Bu mulohaza BITTA OG'IR OQIBATNI
    hisobga olmagan edi:

      brauzer to'liq ekranda FAQAT o'sha elementning ostki daraxtini
      chizadi ("top layer"). `<main>` dan tashqaridagi HAMMA NARSA —
      ishtirokchilar/suhbat paneli, yuqori panel, holat chiziqlari —
      ko'rinmay qoladi. Panel `position: fixed` bo'lgani ham yordam
      bermaydi: u boshqa daraxtda.

    Natijada translyatsiya qilayotgan ustoz to'liq ekranga o'tgach
    O'QUVCHILAR RO'YXATINI ham, chatni ham UMUMAN ocholmasdi: katta
    ekranda chat tugmasi `lg:hidden` bilan yashiringan, mobil varaqa
    esa ochilsa ham chizilmasdi. Ustozlar shikoyati aynan shu edi
    ("live paytida studentlar ro'yxati ko'rinmayapti"), sinovda esa
    ko'rinmagan — chunki sinovda hech kim to'liq ekranga o'tmagan.

  ★ ESKI E'TIROZ SHU O'ZGARISH BILAN BIRGA YECHILDI: to'liq ekranda
    panel doimiy ustundan SUZUVCHI varaqaga aylanadi (`chatFloating`),
    ya'ni yopiq turganda video BUTUN kenglikni oladi — eski yechimdan
    ham kengroq. Yuqori panel (~45px) qoladi va bu ataylab: "Yakunlash"
    tugmasi, ishtirokchilar soni va yozuv indikatori dars davomida
    yo'qolmasligi kerak.

  ★ HAQIQAT MANBAI — `document.fullscreenElement`, bizning bayrog'imiz
    EMAS. Brauzerdan `Esc`, `F11` yoki tizim jesti bilan ham chiqish
    mumkin va bunda hech qanday bosish bo'lmaydi; bayroqqa tayansak
    tugma "chiqish" holatida qotib qolardi.

  🔴 iOS SAFARI'DA `Element.requestFullscreen` YO'Q (faqat `<video>`
    uchun `webkitEnterFullscreen`). Shuning uchun tugma qo'llab-
    quvvatlash aniqlangandagina chiziladi — ishlamaydigan tugma
    yolg'on va'da bo'lardi. iPhone'da sahifa allaqachon `h-dvh` bilan
    butun oynani egallaydi, ya'ni yo'qotish katta emas.
*/
const stageRef = useTemplateRef<HTMLElement>('stageRef')

const canFullscreen =
  typeof document !== 'undefined' && document.fullscreenEnabled === true

function syncFullscreen(): void {
  isFullscreen.value = document.fullscreenElement !== null
}

async function toggleFullscreen(): Promise<void> {
  const element = stageRef.value
  if (element === null) return

  try {
    if (document.fullscreenElement !== null) {
      await document.exitFullscreen()
      return
    }

    /*
      ★ CHAT ENDI YOPILMAYDI. Ilgari shu yerda `chatOpen = false` turardi,
      sababi to'liq ekranga o'tadigan element panelni O'Z ICHIGA OLMAS edi
      va ochiq panel "yo'qolgandek" ko'rinardi. Endi panel to'liq ekran
      daraxtining ICHIDA (yuqoridagi izoh) — ya'ni ochiq bo'lsa ochiqligicha
      qoladi va ustoz ro'yxatni yo'qotmaydi.
    */
    await element.requestFullscreen()
  } catch {
    /*
      Brauzer rad etishi mumkin (ruxsat siyosati, iframe `allowfullscreen`
      siz, Telegram WebView). Bu XATO EMAS — hech narsa buzilmaydi,
      shunchaki sahifa o'z holicha qoladi. Toast chiqarish shovqin
      bo'lardi: foydalanuvchi tugmani bosdi va hech narsa o'zgarmadi —
      buni o'zi ko'rib turibdi.
    */
    syncFullscreen()
  }
}

/* ------------------------------- hayot davri ------------------------------- */

onMounted(() => {
  if (!isValidSession) return

  // Video va chat PARALLEL ishga tushadi — biri ikkinchisini kutmaydi.
  void connectMedia()
  void startHub()

  // Chat tarixi (SPEC 5). Kelmasa ham realtime chat ishlayveradi.
  void fetchRecentMessages(sessionId, 50)
    .then((history) => seedMessages(history))
    .catch(() => undefined)

  clockTimer = window.setInterval(() => {
    nowMs.value = Date.now()
  }, 1000)

  // `Esc` va `F11` ham holatni o'zgartiradi — tugma ikonkasi ular bilan
  // ham sinxron qolishi kerak (yuqoridagi izoh).
  document.addEventListener('fullscreenchange', syncFullscreen)
})

onBeforeUnmount(() => {
  if (clockTimer !== null) {
    window.clearInterval(clockTimer)
    clockTimer = null
  }

  document.removeEventListener('fullscreenchange', syncFullscreen)
  // `useLiveKitRoom` va `useLiveHub` o'z tozalashini o'zlari bajaradi
  // (trek'lar detach qilinadi, tinglovchilar olib tashlanadi, ulanish yopiladi).
})
</script>

<template>
  <!--
    ★ TO'LIQ EKRAN ELEMENTI — AYNAN SHU ILDIZ (`stageRef`).
    Ilgari u `<main>` (faqat video) edi; nima uchun o'zgargani skriptdagi
    "TO'LIQ EKRAN" izohida batafsil yozilgan — qisqasi, `<main>` dan
    tashqaridagi ishtirokchilar paneli to'liq ekranda umuman chizilmasdi.
  -->
  <div
    ref="stageRef"
    class="flex h-dvh flex-col overflow-hidden bg-ink-950"
    :style="rootSafeAreaStyle"
  >
    <!-- ============================ Yuqori panel ===========================
      "Orqaga" tugmasi 2026-08-13 da OLIB TASHLANDI (R3, loyiha egasi:
      "livechatda orqaga qaytish button kerakmas").

      NIMA UCHUN XAVFSIZ: u marshrut tarixiga qaytarmasdi — pastdagi QIZIL
      "Darsdan chiqish" tugmasi bilan AYNI `handleLeave` ni chaqirardi, ya'ni
      bitta amalning ikkinchi, kamroq ko'rinadigan nusxasi edi. Xonadan
      chiqishning uch yo'li joyida qoladi: boshqaruv panelidagi qizil tugma,
      "Dars yakunlandi" oynasi va noto'g'ri manzil ekrani.

      ★ CHAP TO'LDIRISH QO'SHILMADI (ataylab): tugma ketgach sarlavha `px-3`
      (yotiq telefonda `px-2`) chegarasiga tushdi — bu ostidagi video
      sahnasining `p-3` / `p-2` chap qirrasi bilan AYNAN bir vertikalda.
      Ilgari sarlavha tugma kengligicha ichkarida turardi va bu ikki qator
      mos kelmasdi; ya'ni tugmaning o'rnini "to'ldirish" tekislikni QAYTA
      buzardi.
    -->
    <header
      class="flex shrink-0 items-center border-b border-line bg-ink-900/80 backdrop-blur"
      :class="isShortLandscape ? 'gap-2 px-2 py-1' : 'gap-3 px-3 py-2.5'"
    >
      <!--
        Yotiq telefonda sarlavha va guruh nomi BITTA qatorga chiqadi.

        ★ Matn HAM, tartib HAM o'zgarmaydi — faqat yo'nalish: ustundan
        qatorga. Yotiq holatda kenglik 700px dan ortiq, ya'ni ikkalasi ham
        qisqarmasdan sig'adi; buning evaziga panel ~18px pastroq bo'ladi.
      -->
      <div
        class="flex min-w-0 flex-1"
        :class="isShortLandscape ? 'items-baseline gap-2' : 'flex-col'"
      >
        <div class="flex min-w-0 items-center gap-2">
          <h1
            class="truncate text-sm font-semibold text-slate-100 sm:text-base"
            v-text="headerTitle"
          />
          <BaseBadge
            v-if="isLive"
            tone="live"
            dot
          >
            Jonli
          </BaseBadge>
        </div>
        <p
          v-if="groupName.length > 0"
          class="truncate text-xs text-slate-500"
          :class="isShortLandscape ? 'min-w-0 flex-1' : ''"
          v-text="groupName"
        />
      </div>

      <div class="flex items-center gap-2">
        <!--
          O'Z ALOQANGIZ — FAQAT MUAMMO BO'LGANDA.

          ★ "Yaxshi" holat CHIZILMAYDI: doim yonib turgan yashil belgi bir
            kunda ko'rinmas bo'lib qoladi va muammo paytida ham sezilmasdi.
            Belgi paydo bo'lishining O'ZI — xabar.

          ⚠️ Banner (`linkWarning`) yopilgandan KEYIN ham bu qoladi: banner
             bir martalik xabar, bu esa joriy HOLAT. Aloqa tiklanganda
             ikkalasi ham o'zi yo'qoladi.
        -->
        <span
          v-if="localQuality === 'poor' || localQuality === 'lost'"
          class="flex items-center gap-1 rounded-md bg-sky-500/10 px-1.5 py-0.5 text-[11px] font-medium text-sky-300"
          :title="localQuality === 'lost'
            ? 'Serverga aloqa uzildi'
            : 'Internet aloqangiz zaif — ovozingiz uzilib eshitilishi mumkin'"
        >
          <AppIcon
            name="wifi-off"
            :size="13"
          />
          <span class="hidden sm:inline">{{ localQuality === 'lost' ? 'Aloqa yo‘q' : 'Zaif aloqa' }}</span>
        </span>

        <!-- ================================================================
          🔴 "YOZUVDA" — ROZILIK INDIKATORI, XONADAGI HAR KIMGA.

          ★ SHARTDA `canManageSession` YO'Q va bu ENG MUHIM tafsilot: 2026-08-13
          da yozuv AVTOMATIK bo'ldi (guruhning `recordEnabled` kaliti), ya'ni
          o'quvchi hech kim tugma bosmagan holda yozib olinadi. Bungacha host
          tugmasi indikator vazifasini bajarardi — lekin FAQAT host uchun.

          Nishon HAQIQIY yozuv holatiga ulanadi (`GET .../recording-status`),
          "guruhda yozuv yoqilgan" degan sozlamaga emas — sabab
          `useRecordingIndicator` izohida.

          ★ `isLive` SHARTI: yozuv faqat jonli darsda ketadi, ya'ni
          rejalashtirilgan/yakunlangan darsda so'rov ham yuborilmaydi.
          Komponentning O'ZI ham yozuv yo'q bo'lsa hech narsa chizmaydi,
          shuning uchun bu yerda ikkinchi shart kerak emas.
        ================================================================= -->
        <button
          v-if="canManageBreakouts"
          type="button"
          class="relative inline-flex items-center gap-1.5 rounded-lg px-2.5 py-1.5 text-xs font-medium ring-1 ring-inset transition-colors"
          :class="breakouts.active.value ? 'bg-brand-500/15 text-brand-200 ring-brand-500/40' : 'bg-ink-800 text-slate-300 ring-line hover:bg-ink-750'"
          @click="breakoutsPanelOpen = !breakoutsPanelOpen"
        >
          <AppIcon
            name="grid"
            :size="14"
          />
          Guruhlar
          <span
            v-if="breakoutHelpCount > 0"
            class="absolute -right-1 -top-1 inline-flex h-4 min-w-4 items-center justify-center rounded-full bg-amber-500 px-1 text-[10px] font-bold text-ink-950"
          >{{ breakoutHelpCount }}</span>
        </button>

        <span
          v-if="isHidden"
          class="inline-flex items-center gap-1.5 rounded-lg bg-ink-800 px-2.5 py-1.5 text-xs font-medium text-slate-300 ring-1 ring-inset ring-line"
          title="Ustoz va o‘quvchilar sizni ko‘rmaydi"
        >
          <AppIcon
            name="eye-off"
            :size="14"
          />
          Ko‘rinmas kuzatuvchi
        </span>

        <RecordingIndicator
          v-if="isLive && isValidSession"
          :session-id="sessionId"
          :is-live="isLive"
        />

        <span
          v-if="countdown !== null"
          class="hidden items-center gap-1.5 rounded-lg bg-ink-800 px-2.5 py-1.5 text-xs font-medium tabular-nums ring-1 ring-inset ring-line sm:inline-flex"
          :class="isEndingSoon ? 'text-amber-300' : 'text-slate-300'"
          title="Dars tugashiga qolgan vaqt"
        >
          <AppIcon
            name="calendar"
            :size="14"
          />
          {{ countdown }}
        </span>
        <span
          v-else-if="overtime !== null"
          class="hidden items-center gap-1.5 rounded-lg bg-red-500/10 px-2.5 py-1.5 text-xs font-medium tabular-nums text-red-300 ring-1 ring-inset ring-red-500/40 sm:inline-flex"
          title="Dars vaqti tugadi — qancha oshib ketgani"
        >
          <AppIcon
            name="clock"
            :size="14"
          />
          Vaqt tugadi +{{ overtime }}
        </span>

        <!--
          ISHTIROKCHILAR SONI — ENDI TUGMA (2026-09-03).

          ★ NIMA UCHUN: raqamning o'zi "xonada 14 kishi" deydi, lekin
          "KIMLAR?" degan savolga javob bermaydi — javob esa yon paneldagi
          tabda yashiringan edi. Ustozlar shikoyati aynan shu edi: dars
          paytida o'quvchilar ro'yxatini topib bo'lmayapti. Endi eng
          ko'zga tashlanadigan raqam to'g'ridan-to'g'ri ro'yxatni ochadi.
        -->
        <button
          type="button"
          class="inline-flex items-center gap-1.5 rounded-lg bg-ink-800 px-2.5 py-1.5 text-xs font-medium text-slate-300 tabular-nums ring-1 ring-inset ring-line transition-colors hover:bg-ink-750 hover:text-slate-100"
          title="Ishtirokchilar ro‘yxati"
          @click="openPeople"
        >
          <AppIcon
            name="users"
            :size="14"
          />
          {{ participantCount }}
          <span class="sr-only">ishtirokchi — ro‘yxatni ochish</span>
        </button>

        <!--
          Yozuvni boshlash/to'xtatish — FAQAT dars egasiga va boshqaruvchiga,
          faqat dars JONLI paytida. O'quvchi bu chaqiruvlardan 403, jonli
          bo'lmagan darsda esa hamma 409 oladi (jonli tekshirilgan).
        -->
        <!--
          🔴 YOZUV BOSHQARUV TUGMASI OLIB TASHLANDI (2026-09-01).

          Loyiha egasining qarori: "qo'lda yozuvni boshlash ham to'xtatish
          ham mumkin bo'lmasin — guruhga yozish-yozmaslik faqat tizimda
          GURUH DARAJASIDA boshqarilsa yetadi".

          Server tomonda ham `POST .../recordings/start` va `.../stop`
          yo'llari o'chirildi, ya'ni bu faqat ko'rinish tozalash emas.

          ⚠️ Yuqoridagi `RecordingIndicator` QOLDI: xonadagi har kim
             yozuv ketayotganini ko'rishi kerak (rozilik).
        -->

        <BaseButton
          v-if="canManageSession && session?.status === 'Scheduled'"
          size="sm"
          variant="success"
          :loading="actionBusy"
          @click="handleStartSession"
        >
          <template #icon>
            <AppIcon
              name="play"
              :size="14"
            />
          </template>
          <span class="hidden sm:inline">Darsni boshlash</span>
        </BaseButton>

        <BaseButton
          v-else-if="canManageSession && isLive"
          size="sm"
          variant="secondary"
          :loading="actionBusy"
          @click="handleEndSession"
        >
          <span class="hidden sm:inline">Yakunlash</span>
          <span class="sm:hidden">Stop</span>
        </BaseButton>
      </div>
    </header>

    <!-- ========================= Holat chiziqlari ==========================
      O'ROV: to'rtta chiziq birdan chiqqanda ular videodan joy o'g'irlamasin
      (`noticeRowClass` izohiga qarang). `max-h` + skroll — yashirish EMAS,
      cheklash: matn to'liq qoladi, kerak bo'lsa surib o'qiladi.
    -->
    <div
      class="scrollbar-slim flex shrink-0 flex-col overflow-y-auto overscroll-contain"
      :class="isShortLandscape ? 'max-h-[25dvh]' : 'max-h-[30dvh]'"
    >
      <div
        v-if="banner !== null"
        class="flex shrink-0 items-center gap-2 border-b text-xs font-medium"
        :class="[BANNER_CLASS[banner.tone], noticeRowClass]"
        role="status"
      >
        <AppIcon
          :name="banner.tone === 'error' ? 'wifi-off' : 'refresh'"
          :size="14"
        />
        <span
          class="flex-1"
          v-text="banner.text"
        />
        <button
          v-if="banner.tone === 'error'"
          type="button"
          class="tap-expand rounded-md px-2 py-0.5 font-semibold underline-offset-2 hover:underline"
          @click="handleRetry"
        >
          Qayta urinish
        </button>
      </div>

      <!--
        Brauzer ovozni avtomatik chalishga ruxsat bermaganda chiqadi.
        Bu holat ilgari HECH QAYERDA ko'rinmasdi: ustoz gapirardi, o'quvchi esa
        sukunatni "mikrofon ishlamayapti" deb tushunardi.
      -->
      <div
        v-if="audioBlocked"
        class="flex shrink-0 items-center gap-2 border-b border-brand-500/25 bg-brand-500/10 text-xs text-brand-200"
        :class="noticeRowClass"
        role="alert"
      >
        <AppIcon
          name="mic-off"
          :size="14"
        />
        <span class="flex-1">Brauzer ovozni bloklab qo‘ydi.</span>
        <button
          type="button"
          class="tap-expand rounded-md px-2 py-0.5 font-semibold underline-offset-2 hover:underline"
          @click="enableAudio"
        >
          Ovozni yoqish
        </button>
      </div>

      <!--
        ZAIF ALOQA — XATO BANNERIDAN AYRIM.

        🔴 Rangi ham, matni ham boshqacha: bu "amal bajarilmadi" emas,
        "hammasi ishlayapti, lekin internetingiz zaif" degani. Ikkalasini
        bitta qizil/sariq blokka qo'shsak, foydalanuvchi tuzatib
        bo'lmaydigan narsa uchun qo'llab-quvvatlashga yozardi.
      -->
      <div
        v-if="linkWarning !== null"
        class="flex shrink-0 items-center gap-2 border-b border-sky-500/25 bg-sky-500/10 text-xs text-sky-200"
        :class="noticeRowClass"
        role="status"
      >
        <AppIcon
          name="wifi-off"
          :size="14"
          class="shrink-0"
        />
        <span
          class="flex-1"
          v-text="linkWarning"
        />
        <button
          type="button"
          class="tap-expand rounded p-0.5 hover:text-sky-100"
          @click="dismissLinkWarning"
        >
          <AppIcon
            name="close"
            :size="14"
          />
        </button>
      </div>

      <div
        v-if="mediaError !== null"
        class="flex shrink-0 items-center gap-2 border-b border-amber-500/25 bg-amber-500/10 text-xs text-amber-200"
        :class="noticeRowClass"
        role="alert"
      >
        <span
          class="flex-1"
          v-text="mediaError"
        />
        <button
          type="button"
          class="tap-expand rounded p-0.5 hover:text-amber-100"
          @click="dismissMediaError"
        >
          <AppIcon
            name="close"
            :size="14"
          />
        </button>
      </div>

      <!-- Ustoz server orqali mikrofon/kamerani o'chirdi — o'quvchi ko'radi -->
      <div
        v-if="moderationNotice !== null"
        class="flex shrink-0 items-center gap-2 border-b border-sky-500/25 bg-sky-500/10 text-xs text-sky-200"
        :class="noticeRowClass"
        role="status"
      >
        <AppIcon
          name="mic-off"
          :size="14"
          class="shrink-0"
        />
        <span
          class="flex-1"
          v-text="moderationNotice"
        />
        <button
          type="button"
          class="tap-expand rounded p-0.5 hover:text-sky-100"
          @click="dismissModerationNotice"
        >
          <AppIcon
            name="close"
            :size="14"
          />
        </button>
      </div>

      <div
        v-if="actionError !== null"
        class="flex shrink-0 items-center gap-2 border-b border-rose-500/25 bg-rose-500/10 text-xs text-rose-200"
        :class="noticeRowClass"
        role="alert"
      >
        <span
          class="flex-1"
          v-text="actionError"
        />
        <button
          type="button"
          class="tap-expand rounded p-0.5 hover:text-rose-100"
          @click="actionError = null"
        >
          <AppIcon
            name="close"
            :size="14"
          />
        </button>
      </div>
    </div>

    <!-- ============================== Asosiy =============================== -->
    <div
      v-if="!isValidSession"
      class="flex flex-1 items-center justify-center px-6 text-center"
    >
      <div>
        <p class="text-sm font-semibold text-slate-200">
          Dars manzili noto‘g‘ri
        </p>
        <BaseButton
          class="mt-4"
          size="sm"
          variant="secondary"
          @click="router.push({ name: homeRoute })"
        >
          Darslarim
        </BaseButton>
      </div>
    </div>

    <div
      v-else
      class="flex min-h-0 flex-1"
    >
      <!--
        Video + boshqaruv.

        `relative` — yotiq telefonda boshqaruv paneli video USTIDA suzadi
        (pastdagi izohga qarang), shuning uchun tayanch nuqta kerak.
      -->
      <main
        class="relative flex min-w-0 flex-1 flex-col bg-ink-950"
        :class="isShortLandscape ? 'p-2' : 'gap-3 p-3'"
      >
        <BreakoutBanner
          v-if="showStudentBreakoutBanner && breakoutState !== null"
          class="-mx-3 -mt-3"
          :state="breakoutState"
          :remaining-ms="breakouts.remainingMs.value"
          :help-raised="breakouts.helpRaised.value"
          :busy="breakouts.busy.value"
          :turn="breakouts.turnOf(breakoutState.rooms[0])"
          :user-id="auth.userId"
          @help="breakouts.toggleHelp"
        />

        <VideoStage
          :tiles="tiles"
          :host-user-id="hostUserId"
          :status="mediaStatus"
          :role-by-user-id="roleByUserId"
          :connection-error="mediaConnectionError"
          :can-moderate="canManageSession && currentRoomKey === null"
          :moderating="moderating"
          @retry="handleRetry"
          @moderate="handleModerate"
        />

        <!--
          Yotiq telefonda boshqaruv paneli OQIMDAN CHIQADI va video ustida
          suzadi. Sabab: 44px tugmalar + o'rov = ~60px, bu 390px balandlikning
          15% i. Panelning o'zida `bg-ink-900/90 backdrop-blur` bor, ya'ni
          video ustida ham o'qiladi — bu Zoom/Meet dagi bir xil naqsh.

          ★ `pointer-events-none` o'rovda, `pointer-events-auto` panelda:
          aks holda ko'rinmas to'liq kenglikdagi qatlam videoning pastki
          qismidagi bosishlarni yutib qo'yardi.
          ★ Tik holatda hech narsa o'zgarmaydi — panel avvalgidek oqimda.
        -->
        <div
          class="flex justify-center"
          :class="
            isShortLandscape
              ? 'pointer-events-none absolute inset-x-0 bottom-2 z-10 px-2'
              : 'shrink-0'
          "
        >
          <MediaControlBar
            class="pointer-events-auto"
            :is-mic-on="isMicOn"
            :is-camera-on="isCameraOn"
            :is-screen-sharing="isScreenSharing"
            :can-share-screen="isHost || currentRoomKey !== null"
            :can-share-book="isHost"
            :is-book-sharing="isCanvasSharing"
            :hand-raised="handRaised"
            :can-raise-hand="isStudent"
            :mic-pending="micPending"
            :camera-pending="cameraPending"
            :screen-pending="screenPending"
            :disabled="sessionEnded"
            :can-open-chat="chatFloating"
            :unread-count="chatUnread"
            :is-fullscreen="isFullscreen"
            :can-fullscreen="canFullscreen"
            @toggle-mic="toggleMic"
            @toggle-camera="toggleCamera"
            @toggle-screen="toggleScreenShare"
            @toggle-book="handleToggleBook"
            @toggle-hand="handleToggleHand"
            @toggle-chat="openChat"
            @toggle-fullscreen="toggleFullscreen"
            @leave="handleLeave"
          />
        </div>
      </main>

      <!-- Ustozning ichki guruhlar paneli — o'ng tomonda suzadi. -->
      <div
        v-if="canManageBreakouts && breakoutsPanelOpen"
        class="fixed inset-y-0 right-0 z-50 flex w-full border-l border-line shadow-2xl md:w-[380px]"
      >
        <BreakoutPanel
          class="w-full"
          :state="breakoutState"
          :busy="breakouts.busy.value"
          :remaining-ms="breakouts.remainingMs.value"
          :current-room="currentRoomKey"
          :speaking="breakoutMonitor.speaking.value"
          :connected="breakoutMonitor.connected.value"
          :student-count="onlineStudentCount"
          :turn-of="breakouts.turnOf"
          @start="breakouts.start"
          @move="breakouts.move"
          @close="breakouts.close"
          @visit="breakouts.visit"
          @dismiss="breakoutsPanelOpen = false"
        />
      </div>

      <!--
        Suzuvchi panel uchun fon qoplamasi. `bg-black/60` ATAYLAB qoldirildi
        (yorug' temaga o'tkazilmadi): bu ekran `[data-surface='stage']` ostida —
        sahna baribir to'q, ostida esa video oqadi. Yorug' `slate-900/35`
        qatlami u yerda videoni oqartirib, chat panelini "havoda" qoldirardi.

        ★ `lg:hidden` O'RNIGA `chatFloating`: to'liq ekranda katta ekranda ham
        panel suzuvchi bo'ladi, ya'ni qoplama ham kerak (CSS chegarasi bu
        holatni bila olmasdi).
      -->
      <div
        v-if="chatFloating && chatOpen"
        class="fixed inset-0 z-30 bg-black/60"
        aria-hidden="true"
        @click="chatOpen = false"
      />

      <!--
        BITTA ChatPanel nusxasi: mobilda pastdan chiquvchi panel, katta ekranda
        o'ng ustun. Ikkita nusxa qilinsa — xabarlar DOM'da ikki barobar bo'lardi.

        UCH BOSQICH (planshet bosqichi 2026-08-13 da qo'shildi):
         • < md (768px) — butun ekranni egallovchi varaqa, pastdan chiqadi.
         • md…lg — O'NG TOMONDAN chiquvchi 380px lik varaqa: chapda video
           KO'RINIB TURADI. Ilgari iPad tik holatida (768px) chat butun
           videoni bosib qolardi, holbuki ekranda ikkalasiga ham joy bor.
         • ≥ lg (1024px) — oqimdagi doimiy o'ng ustun.

        ★ NEGA md'da DOIMIY USTUN EMAS: yon menyu ham, jadvallar ham `lg:` da
        ochiladi (loyiha egasining 2026-08-13 dagi qarori, `style.css`
        "CHEGARALAR" izohi). Planshetda chatni doimiy ustunga aylantirish
        `md` ni ikkinchi "desktop" chegarasiga aylantirardi — o'rniga
        planshet oraliq xulqni oladi: qoplama, lekin YARIM ekranli.

        🔴 USTUN/VARAQA TANLOVI CSS'DAN JS'GA KO'CHIRILDI (2026-09-03).
        Ilgari u `hidden` + `lg:flex lg:static` bilan qilinardi va TO'LIQ
        EKRAN holatini bila olmasdi: katta ekranda panel doimiy ustun bo'lib
        qolar, doimiy ustun esa to'liq ekran daraxtidan tashqarida edi —
        ya'ni ekranda umuman chizilmasdi. Endi qaror `chatFloating` da
        (sabab va qoida — uning izohida) va u ikkala shartni ham biladi.

        ★ `max-md:` va `md:` — bir-birini ISTISNO qiluvchi media so'rovlar,
        shuning uchun Tailwind tartibiga bog'liq emas.
      -->
      <!--
        ⚠️ `v-if` EMAS, `hidden` KLASSI. Panel yopilganda ham DOM'da qoladi:
        aks holda `ChatPanel` unmount bo'lib, yozilayotgan xabar matni,
        skroll holati va o'qilmaganlar hisobi yo'qolardi. Mobil varaqa kun
        davomida o'nlab marta ochilib-yopiladi — bu sezilarli yo'qotish.
      -->
      <div
        class="min-h-0 flex-col border-line bg-ink-900"
        :class="
          !chatFloating
            ? 'flex w-[380px] shrink-0 border-l xl:w-[420px]'
            : chatOpen
              ? 'fixed z-40 flex shadow-2xl max-md:inset-0 max-md:animate-sheet-up md:inset-y-0 md:right-0 md:w-[380px] md:animate-drawer-in md:border-l'
              : 'hidden'
        "
        :style="chatSheetStyle"
      >
        <ChatPanel
          v-model:tab="chatTab"
          class="w-full flex-1"
          :messages="messages"
          :current-user-id="auth.userId"
          :role-by-user-id="roleByUserId"
          :participants="participants"
          :absent-members="absentMembers"
          :participant-count="participantCount"
          :raised-hands="raisedHands"
          :status="chatStatus"
          :can-send="canSend"
          :is-sending="isSending"
          :cooldown-remaining-ms="cooldownRemainingMs"
          :notice="chatNotice"
          :session-ended="sessionEnded"
          :send="sendMessage"
          @retry="retryHub"
          @dismiss-notice="dismissNotice"
          @close="chatOpen = false"
          @unread-change="chatUnread = $event"
        />
      </div>
    </div>

    <!-- ========================= Dars yakunlandi ========================== -->
    <div
      v-if="endedView"
      class="fixed inset-0 z-50 flex items-center justify-center bg-ink-950/90 px-6 backdrop-blur"
    >
      <div class="w-full max-w-sm rounded-2xl bg-ink-900 p-6 text-center ring-1 ring-inset ring-line">
        <div
          class="mx-auto flex size-12 items-center justify-center rounded-2xl bg-brand-500/15 text-brand-300"
        >
          <AppIcon
            name="check"
            :size="24"
          />
        </div>
        <h2 class="mt-4 text-lg font-semibold text-slate-100">
          Dars yakunlandi
        </h2>
        <p class="mt-1 text-sm text-slate-400">
          Qatnashganingiz uchun rahmat.
        </p>
        <!-- Host xato yakunlagan bo'lsa — 5 daqiqa ichida qaytaradi. -->
        <template v-if="reopenLeftMs > 0">
          <BaseButton
            class="mt-5"
            block
            :loading="actionBusy"
            @click="handleReopenSession"
          >
            Darsni qayta ochish
          </BaseButton>
          <p class="mt-1.5 text-xs text-slate-400">
            Xato yakunlagan bo‘lsangiz — yana {{ reopenLeftText }} ichida qaytarish mumkin.
          </p>
          <p
            v-if="actionError !== null"
            class="mt-2 text-xs text-rose-300"
            role="alert"
            v-text="actionError"
          />
        </template>
        <BaseButton
          class="mt-3"
          block
          :variant="reopenLeftMs > 0 ? 'secondary' : 'primary'"
          @click="router.push({ name: homeRoute })"
        >
          Darslarim ro‘yxatiga
        </BaseButton>
      </div>
    </div>
  </div>

  <!--
    KITOB TAXTASI PANELI — `<Teleport to="body">` bilan, sahifa ildizidan
    TASHQARIDA e'lon qilinadi (ichki oynalar naqshi). Faqat hostda
    ochiladi; `board` sahifa darajasida — panel yopilsa ham ulashuv
    davom etadi.
  -->
  <BookSharePanel
    v-if="isHost"
    :open="bookPanelOpen"
    :board="board"
    :sharing="isCanvasSharing"
    :share-pending="canvasSharePending"
    @close="bookPanelOpen = false"
    @start-share="startBookShare"
    @stop-share="stopBookShare"
  />
</template>
