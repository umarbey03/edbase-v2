import { defineStore } from 'pinia'
import { computed, ref, shallowRef, watch } from 'vue'

import {
  fetchMe,
  fetchTelegramLoginStatus,
  loginWithTelegram as telegramLoginRequest,
  logout as logoutRequest,
  requestPhoneCode as requestPhoneCodeRequest,
  startTelegramLogin as startTelegramLoginRequest,
  verifyPhoneCode as verifyPhoneCodeRequest,
  verifyTelegramLogin as verifyTelegramLoginRequest,
} from '@/entities/user'
import type { User } from '@/entities/user'
import { clearTokens, getRefreshToken, onAuthExpired, refreshAccessToken, setTokens } from '@/shared/api'
import { clearFileCache, setFileCacheScope } from '@/shared/lib/file-cache'
import type {
  AuthResponse,
  PhoneCodeResponse,
  TelegramLoginStartResponse,
  TelegramLoginStatusResponse,
} from '@/shared/types'

/**
 * Autentifikatsiya store'i.
 *
 * Token'larning O'ZI bu yerda saqlanmaydi — ular `shared/api/tokens.ts` da
 * (access xotirada, refresh localStorage'da). Store faqat foydalanuvchi profili va
 * sessiya holatini boshqaradi. Shu tufayli `http.ts` store'ga bog'lanmaydi
 * (aylanma import bo'lmaydi).
 */
export const useAuthStore = defineStore('auth', () => {
  // `shallowRef` — `User` oddiy o'zgarmas obyekt, chuqur proksi shart emas.
  const user = shallowRef<User | null>(null)

  /*
    Chat fayllari keshi (2026-12-07) — faqat kirgan foydalanuvchiga va
    faqat o'zining alohida keshiga yoziladi (`shared/lib/file-cache.ts`).
  */
  watch(user, (current) => setFileCacheScope(current?.id ?? null), { immediate: true })
  const isReady = ref(false)

  // Sahifa yangilanganda bir nechta guard bir vaqtda `bootstrap()` chaqirishi mumkin —
  // bitta-uchish (single-flight) qilib qo'yamiz.
  let bootstrapPromise: Promise<void> | null = null

  const isAuthenticated = computed(() => user.value !== null)
  const displayName = computed(() => user.value?.fullName ?? '')
  const role = computed(() => user.value?.role ?? null)
  const userId = computed(() => user.value?.id ?? null)

  /**
   * Muvaffaqiyatli javobni SESSIYAGA aylantiradi.
   *
   * ★ IKKALA kirish eshigi (telefon + kod va Telegram Mini App) shu YAGONA
   * funksiyadan o'tadi. Har biri o'zi `setTokens` chaqirsa, kelajakda
   * sessiyaga qo'shiladigan qadam (masalan tokenni boshqacha saqlash yoki
   * audit) bittasida esdan chiqib, ikki yo'l bir-biridan uzoqlashardi —
   * eski tizimning Telegram zaifligi ham aynan shunday "ikkinchi yo'l"
   * bo'lgani uchun paydo bo'lgan edi.
   *
   * ⚠️ Uchinchi eshik (email + parol) 2026-08-13 da OLIB TASHLANDI.
   */
  function applySession(response: AuthResponse): User {
    setTokens({ accessToken: response.accessToken, refreshToken: response.refreshToken })
    user.value = response.user
    isReady.value = true
    return response.user
  }

  /**
   * 1-BOSQICH: telefon raqamiga bir martalik kod so'rash.
   *
   * 🔴 SESSIYA OCHILMAYDI va foydalanuvchi hali ANIQLANMAYDI — bu ataylab.
   * Javob raqam bazada bor yoki yo'qligidan qat'i nazar AYNI bo'ladi
   * (hisob sanashga qarshi), shuning uchun bu yerdan "foydalanuvchi
   * topildi" degan xulosa chiqarib bo'lmaydi va chiqarishga urinmaslik
   * kerak.
   */
  async function requestPhoneCode(phone: string): Promise<PhoneCodeResponse> {
    return requestPhoneCodeRequest({ phone })
  }

  /** 2-BOSQICH: kodni tasdiqlash — SESSIYA aynan shu yerda ochiladi. */
  async function verifyPhoneCode(phone: string, code: string): Promise<User> {
    return applySession(await verifyPhoneCodeRequest({ phone, code }))
  }

  /*
    ══════════════════════════════════════════════════════════════════════
    BOT ORQALI KIRISH — DEEP-LINK OQIMI (2026-08-28)

    Uch qadam va ularning ORASIDA HOLAT SAQLANMAYDI (store'da `ref` yo'q):
    chipta sahifaning O'ZIDA, `sessionStorage` da yashaydi. Sabab —
    oqim BITTA ekranga tegishli va uni store'ga ko'chirish "kirish
    sahifasidan chiqib ketilganda kim tozalaydi?" degan savolni tug'dirardi.
    ══════════════════════════════════════════════════════════════════════
  */

  /** 1-BOSQICH: chipta ochish va bot havolasini olish. Sessiya OCHILMAYDI. */
  async function startTelegramLogin(): Promise<TelegramLoginStartResponse> {
    return startTelegramLoginRequest()
  }

  /** 2-BOSQICH: chipta holatini so'rash. Sessiya OCHILMAYDI. */
  async function telegramLoginStatus(
    token: string,
    options?: { signal?: AbortSignal },
  ): Promise<TelegramLoginStatusResponse> {
    return fetchTelegramLoginStatus(token, options)
  }

  /** 3-BOSQICH: kodni tasdiqlash — SESSIYA aynan shu yerda ochiladi. */
  async function verifyTelegramLogin(token: string, code: string): Promise<User> {
    return applySession(await verifyTelegramLoginRequest({ token, code }))
  }

  /**
   * Telegram Mini App orqali kirish.
   *
   * 🔴 `initData` bu yerda ham, quyi qatlamda ham PARCHALANMAYDI va
   * saqlanmaydi: u faqat argument sifatida o'tib, so'rov tanasiga tushadi.
   * Kimligini server imzodan aniqlaydi — frontend hech qanday shaxsiy
   * ma'lumot (telefon, `telegramId`) yubormaydi.
   */
  async function loginWithTelegram(initData: string): Promise<User> {
    return applySession(await telegramLoginRequest(initData))
  }

  async function logout(): Promise<void> {
    // Tizimdan chiqqan foydalanuvchining saqlangan chat fayllari telefonda qolmasin.
    const leaving = user.value?.id
    if (leaving !== undefined) void clearFileCache(leaving)
    try {
      await logoutRequest()
    } catch {
      // Server javob bermasa ham lokal sessiyani tozalaymiz.
    }
    clearTokens()
    user.value = null
  }

  async function reloadProfile(): Promise<void> {
    user.value = await fetchMe()
  }

  /** Ilova ishga tushganda sessiyani tiklaydi (refresh token bo'lsa). */
  function bootstrap(): Promise<void> {
    if (isReady.value) return Promise.resolve()
    if (bootstrapPromise !== null) return bootstrapPromise

    bootstrapPromise = (async () => {
      if (getRefreshToken() === null) return
      try {
        await refreshAccessToken()
        await reloadProfile()
      } catch {
        clearTokens()
        user.value = null
      }
    })().finally(() => {
      isReady.value = true
      bootstrapPromise = null
    })

    return bootstrapPromise
  }

  // Refresh ham ishlamay qolganda (`http.ts` xabar beradi) profilni tozalaymiz.
  onAuthExpired(() => {
    user.value = null
  })

  return {
    user,
    userId,
    role,
    displayName,
    isReady,
    isAuthenticated,
    bootstrap,
    loginWithTelegram,
    logout,
    reloadProfile,
    requestPhoneCode,
    startTelegramLogin,
    telegramLoginStatus,
    verifyPhoneCode,
    verifyTelegramLogin,
  }
})
