/**
 * TAHLIL MATNIDAGI VIDEO VAQT BELGILARI (2026-11-30).
 *
 * Tahlilchi videoni to'xtatib "[12:34] tushuntirish sust" deb yozadi. Belgi
 * oddiy matn sifatida saqlanadi (server sxemasi o'zgarmaydi), o'qishda esa
 * bosiladigan tugmaga aylanadi va videoni AYNAN o'sha joyga olib boradi.
 */

/** `[m:ss]` yoki `[h:mm:ss]`. */
const STAMP = /\[(\d{1,2}):(\d{2})(?::(\d{2}))?\]/g

export function formatStamp(totalSeconds: number): string {
  const s = Math.max(0, Math.floor(totalSeconds))
  const h = Math.floor(s / 3600)
  const m = Math.floor((s % 3600) / 60)
  const sec = String(s % 60).padStart(2, '0')
  return h > 0 ? `${h}:${String(m).padStart(2, '0')}:${sec}` : `${m}:${sec}`
}

export interface StampSegment {
  text: string
  /** `null` — oddiy matn; son — belgi (video soniyasi). */
  seconds: number | null
}

export function splitStamps(text: string): StampSegment[] {
  const out: StampSegment[] = []
  let last = 0
  for (const match of text.matchAll(STAMP)) {
    const index = match.index
    if (index > last) out.push({ text: text.slice(last, index), seconds: null })
    const a = Number(match[1])
    const b = Number(match[2])
    const c = match[3] === undefined ? null : Number(match[3])
    const seconds = c === null ? a * 60 + b : a * 3600 + b * 60 + c
    out.push({ text: match[0].slice(1, -1), seconds })
    last = index + match[0].length
  }
  if (last < text.length) out.push({ text: text.slice(last), seconds: null })
  return out
}
