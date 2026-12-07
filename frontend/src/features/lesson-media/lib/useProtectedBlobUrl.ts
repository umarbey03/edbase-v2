import { useQuery } from '@tanstack/vue-query'
import { computed, onScopeDispose, ref, watch } from 'vue'
import type { ComputedRef, Ref } from 'vue'

import { readCachedFile, withDownloadSlot, writeCachedFile } from '@/shared/lib/file-cache'

import { toUserMessage } from '@/shared/api'
import type { DownloadedFile } from '@/shared/api'

/**
 * ========================================================================
 * HIMOYALANGAN FAYLNI KO'RSATISH (`Authorization` + Blob URL)
 * ========================================================================
 *
 * MUAMMO: media endpointlari (`/lessons/assets/{id}`,
 * `/assignments/attachments/{id}`, `/submissions/files/{id}`) `Authorization`
 * sarlavhasini TALAB qiladi, brauzer esa `<img src>` / `<audio src>`
 * so'rovlarida uni YUBORMAYDI — oddiy havola doim 401 olardi.
 *
 * YECHIM (loyihada allaqachon isbotlangan naqsh — `SubmissionAttachment.vue`):
 * fayl token bilan Blob sifatida olinadi va `URL.createObjectURL` bilan
 * ko'rsatiladi.
 *
 * ★ SHU FAYL NIMA UCHUN BOR: naqsh IKKI YANGI joyda kerak bo'ldi (imtihon
 * rasmi va vazifa sharti biriktirmasi). Uni har joyda qayta yozish —
 * `revokeObjectURL` ni bir joyda unutish demakdir, ya'ni xotira oqishi.
 *
 * ⚠️ TO'G'RI JOYI `shared/lib/useProtectedBlobUrl.ts` BO'LARDI (uni
 * `entities/assignment/ui/SubmissionAttachment.vue` ham ishlatishi kerak),
 * lekin bu topshiriqda `shared/lib/**` ga tegish TAQIQLANGAN. Ko'chirish
 * hisobotda alohida ish sifatida taklif qilingan.
 *
 * 🔴 XOTIRA: `createObjectURL` Blob'ni brauzerda USHLAB TURADI va sahifa
 * yopilgunicha o'zi bo'shalmaydi. Shuning uchun manzil (1) fayl almashganda,
 * (2) skoup yo'q qilinganda darhol bekor qilinadi. Ustoz 50 ta ishni ketma-ket
 * ko'rsa, tozalashsiz seans oxirida brauzer yuzlab megabayt ushlab turardi.
 *
 * 🔴 VIDEO UCHUN ISHLATILMAYDI: 1 GB fayl butunlay xotiraga tushardi va
 * `Range` (seek) ma'nosini yo'qotardi. Video pleyeri qisqa muddatli asset
 * tokeni bilan alohida vazifada quriladi.
 */

export interface ProtectedBlob {
  /** `null` — hali yuklanmagan yoki xato. */
  url: Ref<string | null>
  fileName: ComputedRef<string>
  blob: ComputedRef<Blob | null>
  isPending: ComputedRef<boolean>
  isFetching: ComputedRef<boolean>
  errorMessage: ComputedRef<string | null>
  refetch: () => void
}

export function useProtectedBlobUrl(
  cacheKey: string,
  id: () => number | null,
  fetcher: (id: number, options: { signal?: AbortSignal }) => Promise<DownloadedFile>,
  options: {
    /**
     * Chat fayli (2026-12-07): telefonda saqlanadi va bir vaqtda ko'pi bilan
     * 3 ta yuklanadi (`shared/lib/file-cache.ts`).
     */
    persist?: boolean
    /** `false` bo'lsa hali yuklanmaydi (masalan xabar ekranda emas). */
    active?: () => boolean
  } = {},
): ProtectedBlob {
  const enabled = computed(() => id() !== null && (options.active?.() ?? true))

  async function load(current: number, signal: AbortSignal): Promise<DownloadedFile> {
    if (options.persist !== true) return fetcher(current, { signal })

    const key = `${cacheKey}:${current}`
    const cached = await readCachedFile(key)
    if (cached !== null) return cached

    const downloaded = await withDownloadSlot(() => fetcher(current, { signal }), signal)
    void writeCachedFile(key, downloaded)
    return downloaded
  }

  /*
    Blob TanStack Query keshida yashaydi: bitta fayl ikki joyda ochilsa
    QAYTA yuklanmaydi. `staleTime: Infinity` — fayl mazmuni o'zgarmaydi;
    `gcTime` esa ATAYLAB qisqa, chunki kesh Blob'larni ushlab turadi.
  */
  const query = useQuery({
    queryKey: computed(() => [cacheKey, id()]),
    queryFn: ({ signal }) => {
      const current = id()
      // `enabled` tufayli bu holat yuz bermaydi; tur xavfsizligi uchun.
      if (current === null) throw new Error('Fayl tanlanmagan.')
      return load(current, signal)
    },
    enabled,
    staleTime: Number.POSITIVE_INFINITY,
    gcTime: 2 * 60_000,
    retry: false,
  })

  const url = ref<string | null>(null)

  function release(): void {
    if (url.value === null) return
    URL.revokeObjectURL(url.value)
    url.value = null
  }

  watch(
    () => query.data.value,
    (downloaded) => {
      // Eski manzil AVVAL bekor qilinadi — aks holda oldingi faylning Blob'i
      // xotirada qolib ketardi.
      release()
      if (downloaded !== undefined) url.value = URL.createObjectURL(downloaded.blob)
    },
    { immediate: true },
  )

  onScopeDispose(release)

  return {
    url,
    fileName: computed(() => query.data.value?.fileName ?? 'fayl'),
    blob: computed(() => query.data.value?.blob ?? null),
    // Hali ekranga chiqmagan (`active` false) fayl ham "yuklanmoqda" joyini egallaydi.
    isPending: computed(() => id() !== null && query.isPending.value),
    isFetching: computed(() => query.isFetching.value),
    errorMessage: computed(() =>
      query.error.value !== null ? toUserMessage(query.error.value) : null,
    ),
    refetch: () => {
      void query.refetch()
    },
  }
}
