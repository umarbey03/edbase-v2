import type { BreakoutRoomDto, BreakoutStateDto } from '../api/breakout-api'

/**
 * Ichki guruh taymeri — navbat hisobi va signal (2026-12-18, ustozlar fikri).
 *
 * ★ NAVBAT REJIMI: ustoz guruhga 4 daqiqa berdi, guruhda 4 o'quvchi — har
 *   biriga 1 daqiqa. Navbat uzunligi serverda (`turnSeconds`), tartib —
 *   `members` tartibi. Hamma klient bir xil `startedAt` dan sanaydi, shuning
 *   uchun signal guruhdagilarda bir vaqtda chalinadi; server so'rovi kerak emas.
 * ★ UMUMIY VAQT (jamoaviy ish): navbat yo'q, faqat vaqt tugaganda signal.
 */

export interface BreakoutTurn {
  /** 0 dan boshlanadi. */
  index: number
  count: number
  /** Navbatdagi o'quvchi; a'zolar kamaygan bo'lsa `null`. */
  memberName: string | null
  /** Shu navbat tugashigacha (ms). */
  remainingMs: number
}

export function currentTurn(
  state: BreakoutStateDto | null,
  room: BreakoutRoomDto | null | undefined,
  nowMs: number,
): BreakoutTurn | null {
  if (state === null || !state.active || !state.perStudentTurns) return null
  if (room === null || room === undefined || room.turnSeconds === null || room.turnSeconds <= 0) return null
  if (state.startedAt === null) return null

  const started = new Date(state.startedAt).getTime()
  if (Number.isNaN(started)) return null

  const turnMs = room.turnSeconds * 1000
  const count = Math.max(1, room.members.length)
  const elapsed = Math.max(0, nowMs - started)
  const index = Math.min(count - 1, Math.floor(elapsed / turnMs))
  const remainingMs = Math.max(0, (index + 1) * turnMs - elapsed)

  return {
    index,
    count,
    memberName: room.members[index]?.displayName ?? null,
    remainingMs,
  }
}

let context: AudioContext | null = null

/**
 * Qisqa "ding-ding" — navbat almashdi yoki vaqt tugadi. Fayl yuklanmaydi,
 * ovoz shu yerda yasaladi. `final` — pastroq va uzunroq (vaqt tugadi).
 * Brauzer ovozni bloklasa (sahifa bilan hali muloqot bo'lmagan) — jim o'tadi.
 */
export function playTurnSignal(final = false): void {
  try {
    const Ctor = window.AudioContext as typeof AudioContext | undefined
    if (Ctor === undefined) return
    context ??= new Ctor()
    const ctx = context
    if (ctx.state === 'suspended') void ctx.resume().catch(() => undefined)

    const notes = final ? [660, 520, 440] : [880, 1175]
    const step = final ? 0.28 : 0.18
    notes.forEach((frequency, i) => {
      const at = ctx.currentTime + i * step
      const osc = ctx.createOscillator()
      const gain = ctx.createGain()
      osc.type = 'sine'
      osc.frequency.value = frequency
      gain.gain.setValueAtTime(0.0001, at)
      gain.gain.exponentialRampToValueAtTime(0.35, at + 0.02)
      gain.gain.exponentialRampToValueAtTime(0.0001, at + step * 1.4)
      osc.connect(gain).connect(ctx.destination)
      osc.start(at)
      osc.stop(at + step * 1.5)
    })
  } catch {
    // Ovoz chiqmasa ham taymer ekranda ishlaydi.
  }
}

/** Soniyani "1:30" / "45 soniya" ko'rinishida — panelda oldindan ko'rsatish uchun. */
export function describeSeconds(totalSeconds: number): string {
  const seconds = Math.max(0, Math.floor(totalSeconds))
  const minutes = Math.floor(seconds / 60)
  const rest = seconds % 60
  if (minutes === 0) return `${rest} soniya`
  if (rest === 0) return `${minutes} daqiqa`
  return `${minutes}:${String(rest).padStart(2, '0')}`
}
