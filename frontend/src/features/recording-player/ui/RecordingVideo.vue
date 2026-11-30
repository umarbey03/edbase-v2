<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'

import { useAuthStore } from '@/features/auth/model/auth.store'
import { formatPhone } from '@/shared/lib/phone'
import { BaseSpinner } from '@/shared/ui'

import { useRecordingLink } from '../model/useRecordingLink'

/**
 * YOZUV VIDEOSI — pleyerning O'ZI (oynasiz).
 *
 * 2026-11-30: `RecordingPlayerModal` ichidan ajratildi. Sabab: tahlilchi
 * videoni ko'rib, to'xtatib, YONIDA tahlil yozishi kerak. Ilgari video
 * faqat o'z modalida yashardi va tahlil oynasi bilan bir vaqtda ochilmasdi.
 * Endi modal ham, tahlil ish maydoni ham AYNI pleyerni ishlatadi, ya'ni
 * suv belgisi va havola eskirganda qayta urinish ikki joyda ham bir xil.
 *
 * Suv belgisi (R8) qoidalari va cheklovlari o'zgarmadi — tafsilot
 * `RecordingPlayerModal.vue` sarlavha izohida.
 */
const props = withDefaults(
  defineProps<{
    /** `null` — video uzilgan (yuklash to'xtaydi). */
    recordingId: number | null
    /** Video balandligi chegarasi (Tailwind klassi). */
    maxHeightClass?: string
  }>(),
  { maxHeightClass: 'max-h-[65dvh]' },
)

const emit = defineEmits<{
  /** Ijro holati o'zgardi — ota komponent tugma yorlig'ini yangilaydi. */
  playing: [value: boolean]
}>()

const link = useRecordingLink()
const video = ref<HTMLVideoElement | null>(null)
const auth = useAuthStore()

/** Ko'ruvchining o'z raqami (yoki ism + id). Manba FAQAT `auth/me`. */
const watermark = computed<string>(() => {
  const user = auth.user
  if (user === null) return ''
  const phone = formatPhone(user.phone)
  if (phone.length > 0) return phone
  return `${user.fullName} · #${user.id}`
})

const speed = ref<number>(1)
let retriedAfterError = false

function setSpeed(value: number): void {
  speed.value = value
  if (video.value !== null) video.value.playbackRate = value
}

/** `src` ni bo'shatish SHART — aks holda yuklash oyna yopilgach ham davom etadi. */
function detachVideo(): void {
  const element = video.value
  if (element === null) return
  element.pause()
  element.removeAttribute('src')
  element.load()
}

async function open(recordingId: number): Promise<void> {
  retriedAfterError = false
  speed.value = 1
  const url = await link.load(recordingId)
  if (url === null) return
  const element = video.value
  if (element === null) return
  element.src = url
  element.playbackRate = 1
  void element.play().catch(() => undefined)
}

/** Presigned manzil eskirsa BIR MARTA jimgina qayta olinadi, joy tiklanadi. */
async function handleVideoError(): Promise<void> {
  const recordingId = props.recordingId
  const element = video.value
  if (recordingId === null || element === null) return

  if (retriedAfterError) {
    link.error.value = 'Videoni ochib bo‘lmadi. Havola eskirgan yoki fayl ombori javob bermayapti.'
    return
  }

  retriedAfterError = true
  const position = element.currentTime
  const url = await link.load(recordingId, true)
  if (url === null) return

  element.src = url
  element.addEventListener(
    'loadedmetadata',
    () => {
      element.currentTime = position
      element.playbackRate = speed.value
      void element.play().catch(() => undefined)
    },
    { once: true },
  )
}

/* ------------------------------------------------ tashqi boshqaruv (expose) */

function currentTime(): number {
  return video.value?.currentTime ?? 0
}

function isPlaying(): boolean {
  const element = video.value
  return element !== null && !element.paused && !element.ended
}

function pause(): void {
  video.value?.pause()
}

function togglePlay(): void {
  const element = video.value
  if (element === null || element.src.length === 0) return
  if (element.paused) void element.play().catch(() => undefined)
  else element.pause()
}

function seek(seconds: number): void {
  const element = video.value
  if (element === null) return
  const duration = Number.isFinite(element.duration) ? element.duration : Number.POSITIVE_INFINITY
  element.currentTime = Math.min(Math.max(seconds, 0), duration)
}

function skip(delta: number): void {
  seek(currentTime() + delta)
}

defineExpose({ currentTime, isPlaying, pause, togglePlay, seek, skip, setSpeed, speed })

watch(
  () => props.recordingId,
  (id) => {
    if (id === null) {
      detachVideo()
      link.reset()
      return
    }
    void open(id)
  },
  { immediate: true, flush: 'post' },
)

onBeforeUnmount(detachVideo)
</script>

<template>
  <div>
    <div
      v-if="link.pending.value"
      class="flex h-48 items-center justify-center rounded-xl bg-black"
    >
      <BaseSpinner />
    </div>

    <p
      v-else-if="link.error.value !== null"
      class="rounded-xl border border-rose-500/25 bg-rose-500/10 px-5 py-6 text-center text-sm text-rose-200"
      role="alert"
      v-text="link.error.value"
    />

    <!-- `v-show`: `video` ref'i `open()` paytida DOM'da bo'lishi shart. -->
    <div
      v-show="!link.pending.value && link.error.value === null"
      class="relative"
    >
      <video
        ref="video"
        controls
        playsinline
        class="block w-full rounded-xl bg-black"
        :class="props.maxHeightClass"
        @error="handleVideoError"
        @play="emit('playing', true)"
        @pause="emit('playing', false)"
        @ended="emit('playing', false)"
      />

      <!-- Suv belgisi (R8): `pointer-events-none` MAJBURIY — boshqaruvlar bosilsin. -->
      <div
        v-if="watermark.length > 0"
        class="zn-watermark pointer-events-none absolute inset-0 select-none overflow-hidden rounded-xl"
        aria-hidden="true"
      >
        <div class="zn-watermark__track">
          <span
            class="zn-watermark__text"
            v-text="watermark"
          />
        </div>
      </div>
    </div>
  </div>
</template>

<style scoped>
/* Suv belgisi harakati — sabablar `RecordingPlayerModal.vue` tarixiy izohida. */
.zn-watermark__track {
  position: absolute;
  inset: 0;
  animation: zn-watermark-drift 44s ease-in-out infinite alternate both;
}

.zn-watermark__text {
  display: inline-block;
  white-space: nowrap;
  font-size: clamp(11px, 1.6vw, 15px);
  font-weight: 700;
  letter-spacing: 0.08em;
  color: rgb(255 255 255 / 42%);
  text-shadow: 0 1px 3px rgb(0 0 0 / 55%);
}

@keyframes zn-watermark-drift {
  0% {
    transform: translate(4%, 8%);
  }
  25% {
    transform: translate(48%, 22%);
  }
  50% {
    transform: translate(14%, 48%);
  }
  75% {
    transform: translate(55%, 34%);
  }
  100% {
    transform: translate(30%, 60%);
  }
}

@media (prefers-reduced-motion: reduce) {
  .zn-watermark__track {
    animation: none;
    transform: translate(30%, 20%);
  }
}
</style>
