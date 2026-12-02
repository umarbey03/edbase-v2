import { ref } from 'vue'

/**
 * ════════════════════════════════════════════════════════════════════════
 *  OVOZLI XABARLAR — UMUMIY IJRO HOLATI (Telegram naqshi, 2026-12-02)
 * ════════════════════════════════════════════════════════════════════════
 *
 * ★ BIR VAQTDA BITTA OVOZ: yangisi boshlansa, avvalgisi to'xtaydi.
 * ★ KETMA-KET IJRO: ovoz tugasa, sahifada undan KEYIN turgan ovoz o'zi
 *   boshlanadi (yordamchi ustoz o'quvchining 3 ta ovozini qo'l tegizmay
 *   eshitadi).
 * ★ TEZLIK (1x / 1.5x / 2x) — HAMMA pleerlar uchun bitta, brauzerda eslab
 *   qolinadi (Telegram'dagidek).
 */

export const VOICE_RATES = [1, 1.5, 2] as const
export type VoiceRate = (typeof VOICE_RATES)[number]

const RATE_KEY = 'zn.voiceRate'

function readRate(): VoiceRate {
  try {
    const stored = Number(localStorage.getItem(RATE_KEY))
    return (VOICE_RATES as readonly number[]).includes(stored) ? (stored as VoiceRate) : 1
  } catch {
    return 1
  }
}

export const voiceRate = ref<VoiceRate>(readRate())

export function cycleVoiceRate(): void {
  const index = VOICE_RATES.indexOf(voiceRate.value)
  voiceRate.value = VOICE_RATES[(index + 1) % VOICE_RATES.length] ?? 1
  try {
    localStorage.setItem(RATE_KEY, String(voiceRate.value))
  } catch {
    // Maxfiy oyna — tezlik shu sahifa davomida eslab qolinadi, xolos.
  }
}

export interface VoicePlayerHandle {
  root: () => HTMLElement | null
  play: () => void
  pause: () => void
}

const players = new Set<VoicePlayerHandle>()
let current: VoicePlayerHandle | null = null

export function registerVoicePlayer(handle: VoicePlayerHandle): () => void {
  players.add(handle)
  return () => {
    players.delete(handle)
    if (current === handle) current = null
  }
}

/** Pleer ijroni boshladi — qolganlari to'xtaydi. */
export function claimPlayback(handle: VoicePlayerHandle): void {
  if (current !== null && current !== handle) current.pause()
  current = handle
}

export function releasePlayback(handle: VoicePlayerHandle): void {
  if (current === handle) current = null
}

/** Ovoz tugadi — sahifada undan keyingi ovozni boshlaydi. */
export function playNextAfter(handle: VoicePlayerHandle): void {
  const root = handle.root()
  if (root === null) return

  let next: VoicePlayerHandle | null = null
  let nextRoot: HTMLElement | null = null

  for (const candidate of players) {
    const element = candidate.root()
    if (candidate === handle || element === null) continue
    // `element` `root` dan KEYIN turibdimi.
    if ((root.compareDocumentPosition(element) & Node.DOCUMENT_POSITION_FOLLOWING) === 0) continue
    // Shulardan ENG YAQINI.
    if (nextRoot === null || (element.compareDocumentPosition(nextRoot) & Node.DOCUMENT_POSITION_FOLLOWING) !== 0) {
      next = candidate
      nextRoot = element
    }
  }

  next?.play()
}

/* ------------------------------------------------------------ to'lqin chizig'i */

const peaksCache = new Map<string, number[]>()

interface DecodedVoice {
  peaks: number[]
  durationSeconds: number
}

const durationCache = new Map<string, number>()

/**
 * Ovoz faylidan to'lqin chizig'i (0..1 oralig'ida `bars` ta qiymat) va
 * HAQIQIY davomiylik. Brauzer yozgan WebM sarlavhasida davomiylik yo'q
 * (`audio.duration === Infinity`), shuning uchun u dekodlangan ovozdan olinadi.
 *
 * ⚠️ Dekodlab bo'lmasa (eski Safari WebM'ni bilmaydi) — `null`; pleer tekis
 * chiziq bilan ishlayveradi.
 */
export async function decodeVoice(
  cacheKey: string,
  url: string,
  bars: number,
): Promise<DecodedVoice | null> {
  const cached = peaksCache.get(cacheKey)
  const cachedDuration = durationCache.get(cacheKey)
  if (cached !== undefined && cachedDuration !== undefined) {
    return { peaks: cached, durationSeconds: cachedDuration }
  }

  const Offline = window.OfflineAudioContext as typeof OfflineAudioContext | undefined
  if (Offline === undefined) return null

  try {
    const bytes = await (await fetch(url)).arrayBuffer()
    const context = new Offline(1, 1, 44_100)
    const buffer = await context.decodeAudioData(bytes)
    const data = buffer.getChannelData(0)
    const bucket = Math.max(1, Math.floor(data.length / bars))

    const raw: number[] = []
    for (let bar = 0; bar < bars; bar++) {
      let sum = 0
      const start = bar * bucket
      const end = Math.min(data.length, start + bucket)
      for (let index = start; index < end; index++) {
        const sample = data[index] ?? 0
        sum += sample * sample
      }
      raw.push(Math.sqrt(sum / Math.max(1, end - start)))
    }

    const max = Math.max(...raw, 1e-6)
    const peaks = raw.map((value) => Math.min(1, value / max))

    peaksCache.set(cacheKey, peaks)
    durationCache.set(cacheKey, buffer.duration)
    return { peaks, durationSeconds: buffer.duration }
  } catch {
    return null
  }
}
