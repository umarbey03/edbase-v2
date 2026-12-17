<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'

import { formatDuration, isVoiceRecordingSupported, useVoiceRecorder } from '@/shared/lib/useVoiceRecorder'

import AppIcon from './AppIcon.vue'

/**
 * ════════════════════════════════════════════════════════════════════════
 *  OVOZ YOZISH TUGMASI — Telegram naqshi (2026-12-02)
 * ════════════════════════════════════════════════════════════════════════
 *
 * IKKI USUL, bitta tugma:
 *   • BOSIB TURISH — yozadi; qo'yib yuborilsa YUBORILADI.
 *       ◀ chapga surilsa — BEKOR qilinadi;
 *       ▲ yuqoriga surilsa — QULFLANADI (qo'lni olib, uzoq gapirish mumkin).
 *   • BIR MARTA BOSISH (kompyuterda qulay) — darhol qulflangan rejim:
 *       «×» bekor qiladi, «➤» yuboradi.
 *
 * ★ Tugma elementi yozuv davomida ALMASHMAYDI (faqat ikonka) — aks holda
 *   barmoq ostidagi `pointer capture` yo'qolib, surish ishlamay qolardi.
 * ★ Brauzer yozishni qo'llamasa tugma chizilmaydi — ovozni fayl sifatida
 *   biriktirish yo'li baribir ochiq.
 * ★ Chegaraga yetganda yozuv o'zi to'xtaydi va YUBORILADI (gap yo'qolmasin).
 */
const props = withDefaults(
  defineProps<{
    maxSeconds: number
    maxBytes: number
    disabled?: boolean
    /** Yozish taqiqlangan sabab (masalan kunlik limit) — tugma o'chadi. */
    blockedReason?: string | null
  }>(),
  { disabled: false, blockedReason: null },
)

const emit = defineEmits<{ recorded: [file: File, durationSeconds: number] }>()

type Mode = 'idle' | 'holding' | 'locked'

/** Shuncha px chapga surilsa — bekor. */
const CANCEL_DX = 90
/** Shuncha px yuqoriga surilsa — qulf. */
const LOCK_DY = 70
/** Bundan qisqa bosish — "bir marta bosish" (qulflangan rejim). */
const TAP_MS = 350

const mode = ref<Mode>('idle')
const dragX = ref(0)
const dragY = ref(0)

let discard = false

/*
  ★ KO'RINADIGAN ESLATMA (2026-12-11). Ilgari sabab faqat `title` da edi —
  telefonda u umuman ko'rinmaydi. O'quvchi: "gapirib turganimda to'xtab
  qoldi, davomini yuboray desam tugma bosilmadi" — aslida 1:30 chegarasi va
  kunlik limit edi, lekin buni hech narsa aytmagan.
*/
const notice = ref<string | null>(null)
let noticeTimer: ReturnType<typeof setTimeout> | null = null

function showNotice(text: string): void {
  notice.value = text
  if (noticeTimer !== null) clearTimeout(noticeTimer)
  noticeTimer = setTimeout(() => { notice.value = null }, 6000)
}

onBeforeUnmount(() => {
  if (noticeTimer !== null) clearTimeout(noticeTimer)
})

const recorder = useVoiceRecorder({
  get maxSeconds() { return props.maxSeconds },
  get maxBytes() { return props.maxBytes },
  onRecorded: (result) => {
    mode.value = 'idle'
    if (discard) {
      discard = false
      return
    }
    // Tasodifiy bosish (1 soniyadan qisqa) — xabar emas.
    if (result.durationSeconds < 1) {
      showNotice('Juda qisqa. Tugmani bosib turib gapiring yoki bir marta bosib, keyin «➤» ni bosing.')
      return
    }
    // Chala xabar kunlik ovoz limitini yemasin — yubormaymiz.
    if (recorder.interrupted.value) {
      showNotice('Ekran o‘chdi yoki boshqa ilovaga o‘tildi — yozuv yuborilmadi. Qayta yozing.')
      return
    }
    if (recorder.autoStopped.value) {
      showNotice(`Ovozli xabar ${formatDuration(props.maxSeconds)} gacha bo‘ladi — yozuv shu yerda to‘xtadi va yuborildi.`)
    }
    emit('recorded', result.file, Math.round(result.durationSeconds))
  },
})

/** Oxirgi 10 soniya — vaqt qizarib, tugashi yaqinligini bildiradi. */
const nearLimit = computed(() => props.maxSeconds - recorder.elapsedSeconds.value <= 10)

const supported = isVoiceRecordingSupported()
const blocked = computed(() => props.disabled || props.blockedReason !== null)

watch(recorder.state, (state) => {
  // Ruxsat oynasi ochiq turganda bekor qilingan bo'lsa — kelgan yozuvni to'xtatamiz.
  if (state === 'recording' && mode.value === 'idle') {
    discard = true
    recorder.stop()
  }
  // Xato (ruxsat yo'q, mikrofon band) — rejim boshlang'ichga qaytadi.
  if (state === 'idle' && mode.value !== 'idle' && recorder.errorMessage.value !== null) {
    mode.value = 'idle'
  }
})

let pointerId: number | null = null
let startX = 0
let startY = 0
let pressedAt = 0
let suppressClick = false

function resetDrag(): void {
  dragX.value = 0
  dragY.value = 0
}

function begin(next: Mode): void {
  discard = false
  notice.value = null
  recorder.clearError()
  mode.value = next
  void recorder.start()
}

function send(): void {
  discard = false
  resetDrag()
  if (recorder.state.value === 'recording') recorder.stop()
  else mode.value = 'idle'
}

function cancel(): void {
  discard = true
  resetDrag()
  mode.value = 'idle'
  if (recorder.state.value === 'recording') recorder.stop()
}

function onPointerDown(event: PointerEvent): void {
  if (event.button !== 0 || mode.value !== 'idle') return
  if (blocked.value) {
    if (props.blockedReason !== null) showNotice(props.blockedReason)
    return
  }
  event.preventDefault()
  ;(event.currentTarget as HTMLElement).setPointerCapture(event.pointerId)
  pointerId = event.pointerId
  startX = event.clientX
  startY = event.clientY
  pressedAt = performance.now()
  suppressClick = true
  begin('holding')
}

function onPointerMove(event: PointerEvent): void {
  if (mode.value !== 'holding' || event.pointerId !== pointerId) return
  dragX.value = Math.max(0, startX - event.clientX)
  dragY.value = Math.max(0, startY - event.clientY)
  if (dragX.value > CANCEL_DX) cancel()
  else if (dragY.value > LOCK_DY) {
    resetDrag()
    mode.value = 'locked'
  }
}

function onPointerUp(event: PointerEvent): void {
  if (event.pointerId !== pointerId) return
  pointerId = null
  if (mode.value !== 'holding') return
  resetDrag()
  const quick = performance.now() - pressedAt < TAP_MS
  // Qisqa bosish yoki ruxsat oynasi hali ochiq — qulflangan rejimga o'tamiz.
  if (quick || recorder.state.value !== 'recording') mode.value = 'locked'
  else send()
}

/** Tizim imo-ishorani tortib oldi (masalan aylantirish) — yozuv yo'qolmasin. */
function onPointerCancel(event: PointerEvent): void {
  if (event.pointerId !== pointerId) return
  pointerId = null
  resetDrag()
  if (mode.value === 'holding') mode.value = 'locked'
}

function onClick(event: MouseEvent): void {
  if (suppressClick) {
    suppressClick = false
    return
  }
  if (mode.value === 'locked') {
    send()
    return
  }
  // Klaviatura (Enter / Space) — `detail === 0`.
  if (event.detail === 0 && mode.value === 'idle' && !blocked.value) begin('locked')
}

const buttonLabel = computed(() => {
  if (mode.value === 'locked') return 'Ovozli xabarni yuborish'
  if (mode.value === 'holding') return 'Yozilmoqda — qo‘yib yuborsangiz yuboriladi'
  return 'Ovozli xabar: bosib turing yoki bir marta bosing'
})

const buttonTitle = computed(() =>
  props.blockedReason
  ?? (mode.value === 'idle'
    ? `Ovozli xabar (${formatDuration(props.maxSeconds)} gacha) — bosib turing yoki bosing`
    : buttonLabel.value),
)
</script>

<template>
  <div
    v-if="supported"
    class="relative flex shrink-0 items-center gap-2"
  >
    <div
      v-if="mode !== 'idle'"
      class="flex items-center gap-2 overflow-hidden rounded-full bg-rose-500/15 py-1 pl-3 pr-1.5"
      role="status"
      aria-live="polite"
    >
      <span class="size-2 shrink-0 animate-pulse rounded-full bg-rose-400" />
      <span
        class="text-sm tabular-nums"
        :class="nearLimit ? 'font-semibold text-rose-300' : 'text-rose-100'"
      >
        {{ formatDuration(recorder.elapsedSeconds.value) }} / {{ formatDuration(props.maxSeconds) }}
      </span>
      <span
        v-if="mode === 'holding'"
        class="hidden whitespace-nowrap pr-1.5 text-xs text-rose-200/80 sm:inline"
        :style="{
          transform: `translateX(${-Math.min(dragX, CANCEL_DX)}px)`,
          opacity: String(1 - Math.min(dragX, CANCEL_DX) / CANCEL_DX),
        }"
      >‹ bekor qilish uchun suring</span>
      <button
        v-else
        type="button"
        class="grid size-8 place-items-center rounded-full text-rose-100 hover:bg-rose-500/20"
        aria-label="Yozuvni bekor qilish"
        title="Bekor qilish"
        @click="cancel"
      >
        <AppIcon
          name="trash"
          :size="16"
        />
      </button>
    </div>

    <!-- Qulf ishorasi — bosib turganda tugma ustida. -->
    <div
      v-if="mode === 'holding'"
      class="pointer-events-none absolute bottom-full right-0 mb-2 flex w-10 flex-col items-center gap-1 rounded-full bg-ink-800 py-2 text-slate-300 shadow-lg"
      :style="{ transform: `translateY(${-Math.min(dragY, LOCK_DY) / 2}px)` }"
      aria-hidden="true"
    >
      <AppIcon
        name="lock"
        :size="15"
      />
      <AppIcon
        name="arrow-up"
        :size="13"
      />
    </div>

    <button
      type="button"
      class="grid size-10 shrink-0 touch-none select-none place-items-center rounded-full transition-[transform,background-color] disabled:opacity-50"
      :class="
        mode === 'holding'
          ? 'scale-110 bg-rose-500 text-white'
          : mode === 'locked'
            ? 'bg-brand-500 text-on-brand hover:bg-brand-600'
            : blocked
              ? 'text-slate-500 opacity-60'
              : 'text-slate-300 hover:bg-ink-800 hover:text-slate-100'
      "
      :disabled="mode === 'idle' && props.disabled"
      :aria-label="buttonLabel"
      :title="buttonTitle"
      @pointerdown="onPointerDown"
      @pointermove="onPointerMove"
      @pointerup="onPointerUp"
      @pointercancel="onPointerCancel"
      @click="onClick"
      @contextmenu.prevent
    >
      <AppIcon
        :name="mode === 'locked' ? 'send' : 'mic'"
        :size="mode === 'locked' ? 16 : 19"
      />
    </button>

    <p
      v-if="recorder.errorMessage.value !== null"
      class="absolute bottom-full right-0 mb-2 w-64 rounded-lg bg-ink-900 p-2 text-[11px] text-rose-300 shadow-lg ring-1 ring-line"
      role="alert"
    >
      {{ recorder.errorMessage.value }}
    </p>
    <p
      v-else-if="notice !== null && mode === 'idle'"
      class="absolute bottom-full right-0 mb-2 w-64 rounded-lg bg-ink-900 p-2 text-[11px] text-amber-200 shadow-lg ring-1 ring-line"
      role="status"
      @click="notice = null"
    >
      {{ notice }}
    </p>
  </div>
</template>
