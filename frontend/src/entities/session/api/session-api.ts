import { http } from '@/shared/api'
import type {
  LiveKitJoinDto,
  LiveSessionDto,
  PagedResult,
  SessionStatsDto,
  SessionStatusName,
} from '@/shared/types'

const BASE = '/api/v1/live-sessions'

/** `GET /api/v1/live-sessions/stats` filtri (R31). */
export interface SessionStatsParams {
  status?: SessionStatusName
  groupId?: number
  page?: number
  pageSize?: number
}

/**
 * R31: darslar jadvali — o'quvchi soni, qatnashganlar soni va davomiylik.
 *
 * 🔴 BU YAGONA YO'L. Har dars uchun `/live-sessions/{id}/attendance` ga
 * borish MUMKIN EMAS: bir guruhda 69 tagacha dars bo'ladi va davomat
 * matritsasi aynan shu sababdan 10 ta ustun bilan cheklangan
 * (`attendance-matrix.ts`). Sanoqlar SERVERDA hisoblanadi.
 *
 * ⚠️ Faqat XODIM uchun — o'quvchi 403 oladi.
 */
export function fetchSessionStats(
  params: SessionStatsParams = {},
  options?: { signal?: AbortSignal },
): Promise<PagedResult<SessionStatsDto>> {
  return http.get<PagedResult<SessionStatsDto>>(`${BASE}/stats`, {
    // ★ Nomlar KICHIK harf bilan: endpoint alohida `[FromQuery]`
    //   parametrlarni oladi, `GET /groups` dagidek murakkab model EMAS.
    //   (ASP.NET query nomlarini baribir katta-kichik farqlamasdan
    //   bog'laydi — bu shunchaki serverdagi imzoning aksi.)
    query: {
      status: params.status,
      groupId: params.groupId,
      page: params.page,
      pageSize: params.pageSize,
    },
    signal: options?.signal,
  })
}

/** SPEC 5: `GET /api/v1/live-sessions` */
export function fetchLiveSessions(options?: { signal?: AbortSignal }): Promise<LiveSessionDto[]> {
  return http.get<LiveSessionDto[]>(BASE, { signal: options?.signal })
}

/** SPEC 5: `GET /api/v1/live-sessions/{id}` */
export function fetchLiveSession(
  id: number,
  options?: { signal?: AbortSignal },
): Promise<LiveSessionDto> {
  return http.get<LiveSessionDto>(`${BASE}/${id}`, { signal: options?.signal })
}

/** SPEC 5: `POST /api/v1/live-sessions/{id}/start` — Teacher/Assistant/Admin */
export function startLiveSession(id: number): Promise<LiveSessionDto> {
  return http.post<LiveSessionDto>(`${BASE}/${id}/start`)
}

/** SPEC 5: `POST /api/v1/live-sessions/{id}/end` — Teacher/Assistant/Admin */
export function endLiveSession(id: number): Promise<LiveSessionDto> {
  return http.post<LiveSessionDto>(`${BASE}/${id}/end`)
}

/** `POST /api/v1/live-sessions/{id}/reopen` — host, yakunlangandan keyin 5 daqiqa ichida (2026-12-01). */
export function reopenLiveSession(id: number): Promise<LiveSessionDto> {
  return http.post<LiveSessionDto>(`${BASE}/${id}/reopen`)
}

/**
 * `POST /api/v1/live-sessions/{id}/cancel` (2026-08-16) — FAQAT
 * Academic/Admin (loyiha egasi: "buni qo'lda o'quv va admin bo'limi
 * orqali qilinishi kerak bo'ladi"). Guruh jadvali avtomatik qayta
 * tuziladi — o'rnini bosuvchi dars oxiriga qo'shiladi.
 */
export function cancelLiveSession(id: number, reason?: string): Promise<LiveSessionDto> {
  return http.post<LiveSessionDto>(`${BASE}/${id}/cancel`, { reason })
}

/**
 * SPEC 5: `POST /api/v1/live-sessions/{id}/token` -> `LiveKitJoinDto`.
 * Frontend LiveKit'ga aynan shu javob bilan ulanadi.
 */
export function fetchLiveKitJoin(id: number, signal?: AbortSignal): Promise<LiveKitJoinDto> {
  return http.post<LiveKitJoinDto>(`${BASE}/${id}/token`, undefined, signal === undefined ? undefined : { signal })
}

/** Jonli dars klientining bitta diagnostika hodisasi (2026-09-14). */
export interface LiveClientEvent {
  type: string
  /** Klient soati bo'yicha ISO vaqt. */
  at: string
  reason?: string
  detail?: string
  visibility?: string
  online?: boolean
  network?: string
  attempt?: number
  micOn?: boolean
  cameraOn?: boolean
}

export interface LiveClientInfo {
  userAgent: string
  telegram: boolean
  platform?: string
}

/**
 * `POST /api/v1/live-sessions/{id}/client-events` (2026-09-14).
 *
 * Telefonda o'quvchilar bir darsda ~3 marta chiqib-kiradi va server buning
 * SABABINI ko'rmaydi (sahifa yopildimi, ekran qulflandimi, internet
 * yo'qoldimi). Hodisalar API logiga tushadi — jadval yo'q.
 *
 * `keepalive` — sahifa yopilayotgan lahzada yuborish uchun.
 */
export function postLiveClientEvents(
  id: number,
  client: LiveClientInfo,
  events: readonly LiveClientEvent[],
  keepalive = false,
): Promise<void> {
  return http.post<void>(`${BASE}/${id}/client-events`, { client, events }, { keepalive })
}

/** Ustoz o'chira oladigan oqim turi (server enum'i, satr ko'rinishida). */
export type ParticipantMediaSource = 'Microphone' | 'Camera'

/** Ustoz amali katakchada: oqimni o'chirish yoki o'quvchini darsdan chiqarish (2026-10-31). */
export type ModerationAction = ParticipantMediaSource | 'Remove'

/**
 * `POST /api/v1/live-sessions/{id}/participants/{userId}/mute` (2026-09-09).
 *
 * Ustoz o'quvchining mikrofonini yoki kamerasini O'CHIRADI — Telegram
 * guruh qo'ng'irog'idagi kabi. Amal SERVERDA (LiveKit RoomService) bajariladi,
 * ya'ni o'quvchi klienti hamkorlik qilmasa ham trek jim bo'ladi.
 *
 * ⚠️ FAQAT O'CHIRISH — yoqish yo'q: birovning mikrofonini uning xohishisiz
 * yoqib bo'lmaydi (`livekit.yaml`: `enable_remote_unmute: false`).
 * Yoqishni o'quvchining o'zi pastki paneldan qiladi.
 */
export function muteParticipant(
  sessionId: number,
  userId: number,
  source: ParticipantMediaSource,
): Promise<void> {
  return http.post<void>(`${BASE}/${sessionId}/participants/${userId}/mute`, { source })
}

/**
 * `POST /api/v1/live-sessions/{id}/participants/{userId}/remove` (2026-10-31).
 *
 * Ustoz O'QUVCHINI jonli darsdan chiqaradi: LiveKit xonasidan uziladi va shu
 * dars davomida qayta token olmaydi (server 403). Xodimni chiqarib bo'lmaydi.
 */
export function removeParticipant(sessionId: number, userId: number): Promise<void> {
  return http.post<void>(`${BASE}/${sessionId}/participants/${userId}/remove`)
}
