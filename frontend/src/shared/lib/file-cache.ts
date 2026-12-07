/**
 * ════════════════════════════════════════════════════════════════════════
 *  CHAT FAYLLARI — TELEFONDA SAQLASH (2026-12-07)
 * ════════════════════════════════════════════════════════════════════════
 *
 * Yordamchi ustoz: "har kirganda ovoz va rasmlar qayta yuklanyapti, platforma
 * qotadi; internetsiz eski ovozni eshitib bo'lmaydi". Loglarda ham ko'rindi:
 * chat ochilganda HAMMA fayl qaytadan yuklanib, mobil internetda kerakli ovoz
 * navbatda qolib ketardi (server 200 bergan, telefonga 0 bayt yetgan).
 *
 * Endi chat biriktirmasi bir marta yuklangach brauzerning Cache Storage'ida
 * qoladi — keyingi safar darhol, internetsiz ham ochiladi (Telegram kabi).
 *
 * 🔒 MAXFIYLIK:
 *   • Kesh HAR FOYDALANUVCHIGA ALOHIDA (`zn-files-u{id}`) — bir telefonda
 *     ikki kishi kirsa, biri ikkinchisining faylini ko'rmaydi.
 *   • Tizimdan chiqilganda shu foydalanuvchi keshi O'CHIRILADI.
 *   • Kirmagan holatda (scope yo'q) hech narsa saqlanmaydi.
 *
 * ★ Chegaralar: bitta fayl ≤ 25 MB, jami ≤ 600 ta fayl (eng eskisi chiqadi).
 * ★ Hamma xato jimgina yutiladi: kesh ishlamasa ilova avvalgidek tarmoqdan oladi.
 */

const PREFIX = 'zn-files-u'
const MAX_FILE_BYTES = 25 * 1024 * 1024
const MAX_ENTRIES = 600

let scope: number | null = null

export interface CachedFile {
  blob: Blob
  fileName: string
}

function available(): boolean {
  return typeof caches !== 'undefined' && typeof window !== 'undefined' && window.isSecureContext
}

function cacheName(userId: number): string {
  return `${PREFIX}${userId}`
}

function requestFor(key: string): string {
  return `/__zn-file-cache/${encodeURIComponent(key)}`
}

/** Joriy foydalanuvchi (auth store o'rnatadi). `null` — saqlash o'chiq. */
export function setFileCacheScope(userId: number | null): void {
  scope = userId
}

export async function readCachedFile(key: string): Promise<CachedFile | null> {
  if (scope === null || !available()) return null
  try {
    const cache = await caches.open(cacheName(scope))
    const response = await cache.match(requestFor(key))
    if (response === undefined) return null
    const fileName = decodeURIComponent(response.headers.get('x-file-name') ?? 'fayl')
    return { blob: await response.blob(), fileName }
  } catch {
    return null
  }
}

export async function writeCachedFile(key: string, file: CachedFile): Promise<void> {
  const owner = scope
  if (owner === null || !available() || file.blob.size > MAX_FILE_BYTES) return
  try {
    const cache = await caches.open(cacheName(owner))
    await cache.put(
      requestFor(key),
      new Response(file.blob, {
        headers: {
          'content-type': file.blob.type || 'application/octet-stream',
          'x-file-name': encodeURIComponent(file.fileName),
        },
      }),
    )
    // Eng eskisini chiqarish — `keys()` qo'shilish tartibida qaytadi.
    const keys = await cache.keys()
    for (const old of keys.slice(0, Math.max(0, keys.length - MAX_ENTRIES))) {
      await cache.delete(old)
    }
  } catch {
    // Joy yetmadi yoki brauzer taqiqladi — fayl baribir ko'rsatildi.
  }
}

/** Tizimdan chiqishda — shu foydalanuvchining barcha saqlangan fayllari. */
export async function clearFileCache(userId: number): Promise<void> {
  if (!available()) return
  try {
    await caches.delete(cacheName(userId))
  } catch {
    // e'tiborsiz
  }
}

/* ------------------------------------------------- bir vaqtda yuklash soni */

const MAX_PARALLEL = 3
let running = 0
const waiting: (() => void)[] = []

/**
 * Tarmoq yuklashlarini navbatga qo'yadi: bir vaqtda ko'pi bilan 3 ta.
 * Uzun chatda o'nlab fayl birdaniga so'ralib, mobil internetni bo'g'ib
 * qo'ymasin. Navbatda turganida bekor qilinsa — umuman so'ralmaydi.
 */
export async function withDownloadSlot<T>(task: () => Promise<T>, signal?: AbortSignal): Promise<T> {
  if (running >= MAX_PARALLEL) {
    await new Promise<void>((resolve, reject) => {
      const go = (): void => {
        signal?.removeEventListener('abort', cancel)
        resolve()
      }
      const cancel = (): void => {
        const index = waiting.indexOf(go)
        if (index >= 0) waiting.splice(index, 1)
        reject(new DOMException('Bekor qilindi', 'AbortError'))
      }
      signal?.addEventListener('abort', cancel, { once: true })
      waiting.push(go)
    })
    // Joy bo'shagan yuklashdan TO'G'RIDAN-TO'G'RI o'tdi — `running` o'zgarmaydi.
  } else {
    running += 1
  }
  try {
    return await task()
  } finally {
    const next = waiting.shift()
    if (next !== undefined) next()
    else running -= 1
  }
}
