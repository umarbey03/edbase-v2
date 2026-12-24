import type { MascotMood } from '@/features/mascot'

/**
 * Natija → Nuri kayfiyati va qisqa gap (2026-10-29, rejaning 4.5-bandi).
 * Sof funksiya — test qilinadi, komponentda mantiq yo'q.
 *
 * ★ Nuri hammaga «opa» deydi va "siz"laydi (loyiha egasi, 2026-12-24).
 * 🔴 Gaplar neytral: hech qanday diniy atama yo'q (loyiha qoidasi).
 */
export interface Feedback {
  mood: MascotMood
  text: string
}

export function feedbackMood(right: number, total: number): Feedback {
  if (total <= 0) return { mood: 'encouraging', text: 'Davom etamiz, opa!' }

  const ratio = right / total
  if (ratio >= 1) return { mood: 'celebrate', text: 'Zo‘r, opa! Hammasi to‘g‘ri.' }
  if (ratio >= 0.7) return { mood: 'happy', text: 'Yaxshi, opa! Bitta-ikkita xatoni qayta ko‘ring.' }
  if (ratio >= 0.4) return { mood: 'encouraging', text: 'Opa, yana bir marta tinglab ko‘ring.' }
  return { mood: 'concerned', text: 'Shoshilmang, opa — avval audioni tinglang.' }
}

export function unitDoneFeedback(lessonNumber: number | null): Feedback {
  return {
    mood: 'celebrate',
    text: lessonNumber !== null ? `${lessonNumber}-dars tugadi! Zo‘r ish, opa!` : 'Dars tugadi! Zo‘r ish, opa!',
  }
}
