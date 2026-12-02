<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'

import {
  claimPlayback,
  cycleVoiceRate,
  decodeVoice,
  playNextAfter,
  registerVoicePlayer,
  releasePlayback,
  voiceRate,
} from '@/shared/lib/voice-playback'
import type { VoicePlayerHandle } from '@/shared/lib/voice-playback'

import AppIcon from './AppIcon.vue'

/**
 * ════════════════════════════════════════════════════════════════════════
 *  OVOZLI XABAR PLEERI — Telegram naqshi (2026-12-02)
 * ════════════════════════════════════════════════════════════════════════
 *
 * Brauzerning kulrang `<audio controls>` o'rniga: katta ijro tugmasi,
 * ovozning to'lqin chizig'i (bosib kerakli joyga o'tish mumkin), vaqt,
 * 1x / 1.5x / 2x tezlik va "hali eshitilmagan" nuqtasi.
 *
 * ★ PUFAKCHA ICHIDA TURADI: ranglar `currentColor` dan — o'z xabarda
 *   (brend fon, oq matn) ham, suhbatdosh xabarida ham o'zi moslashadi.
 * ★ Umumiy holat (bitta ovoz, ketma-ket ijro, tezlik) —
 *   `shared/lib/voice-playback.ts`.
 */
const props = withDefaults(
  defineProps<{
    /** Obyekt URL'i (`useProtectedBlobUrl`). */
    src: string
    /** To'lqin chizig'i keshi uchun barqaror kalit (masalan `dm-123`). */
    cacheKey: string
    /** Server saqlagan davomiylik — dekodlashgacha ko'rsatiladi. */
    durationSec?: number | null
    /** "Hali eshitilmagan" nuqtasi. */
    unplayed?: boolean
    unplayedTitle?: string
  }>(),
  { durationSec: null, unplayed: false, unplayedTitle: 'Hali eshitilmagan' },
)

const emit = defineEmits<{ played: [] }>()

const BARS = 36

const root = ref<HTMLElement | null>(null)
const audio = ref<HTMLAudioElement | null>(null)
const playing = ref(false)
const currentTime = ref(0)
const decodedDuration = ref<number | null>(null)
const peaks = ref<number[] | null>(null)
/** `<audio>` bergan davomiylik (WebM'da `Infinity` bo'lishi mumkin). */
const metaDuration = ref<number | null>(null)
let startedOnce = false

const duration = computed(() => {
  if (decodedDuration.value !== null && decodedDuration.value > 0) return decodedDuration.value
  const meta = metaDuration.value
  if (meta !== null && Number.isFinite(meta) && meta > 0) return meta
  return props.durationSec ?? 0
})

const progress = computed(() =>
  duration.value > 0 ? Math.min(1, currentTime.value / duration.value) : 0,
)

/** Ijro paytida — o'tgan vaqt, aks holda — umumiy davomiylik. */
const timeLabel = computed(() =>
  format(playing.value || currentTime.value > 0 ? currentTime.value : duration.value),
)

const bars = computed(() =>
  peaks.value ?? Array.from({ length: BARS }, () => 0.35),
)

const rateLabel = computed(() => `${voiceRate.value}x`)

function format(totalSeconds: number): string {
  const seconds = Math.max(0, Math.floor(totalSeconds))
  return `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`
}

const handle: VoicePlayerHandle = {
  root: () => root.value,
  play: () => { void play() },
  pause: () => audio.value?.pause(),
}

async function play(): Promise<void> {
  const element = audio.value
  if (element === null) return
  claimPlayback(handle)
  element.playbackRate = voiceRate.value
  if (duration.value > 0 && element.currentTime >= duration.value - 0.05) element.currentTime = 0
  try {
    await element.play()
  } catch {
    playing.value = false
  }
}

function toggle(): void {
  if (playing.value) audio.value?.pause()
  else void play()
}

function onPlay(): void {
  playing.value = true
  if (!startedOnce) {
    startedOnce = true
    emit('played')
  }
}

function onPause(): void {
  playing.value = false
  releasePlayback(handle)
}

function onEnded(): void {
  playing.value = false
  currentTime.value = 0
  releasePlayback(handle)
  playNextAfter(handle)
}

function onTimeUpdate(): void {
  const element = audio.value
  if (element !== null) currentTime.value = element.currentTime
}

function onDurationChange(): void {
  const element = audio.value
  if (element !== null) metaDuration.value = element.duration
}

function seekTo(ratio: number): void {
  const element = audio.value
  if (element === null || duration.value <= 0) return
  const clamped = Math.min(1, Math.max(0, ratio))
  element.currentTime = clamped * duration.value
  currentTime.value = element.currentTime
}

function seekFromPointer(event: PointerEvent): void {
  const target = event.currentTarget as HTMLElement
  const rect = target.getBoundingClientRect()
  seekTo((event.clientX - rect.left) / rect.width)
}

let dragging = false

function onWavePointerDown(event: PointerEvent): void {
  dragging = true
  ;(event.currentTarget as HTMLElement).setPointerCapture(event.pointerId)
  seekFromPointer(event)
}

function onWavePointerMove(event: PointerEvent): void {
  if (dragging) seekFromPointer(event)
}

function onWavePointerUp(): void {
  dragging = false
}

function onWaveKeydown(event: KeyboardEvent): void {
  if (duration.value <= 0) return
  const step = 5 / duration.value
  if (event.key === 'ArrowRight') seekTo(progress.value + step)
  else if (event.key === 'ArrowLeft') seekTo(progress.value - step)
  else return
  event.preventDefault()
}

watch(voiceRate, (rate) => {
  if (audio.value !== null) audio.value.playbackRate = rate
})

watch(
  () => props.src,
  async (url) => {
    peaks.value = null
    decodedDuration.value = null
    metaDuration.value = null
    currentTime.value = 0
    const decoded = await decodeVoice(props.cacheKey, url, BARS)
    if (decoded === null || url !== props.src) return
    peaks.value = decoded.peaks
    decodedDuration.value = decoded.durationSeconds
  },
  { immediate: true },
)

let unregister: (() => void) | null = null

onMounted(() => {
  unregister = registerVoicePlayer(handle)
})

onBeforeUnmount(() => {
  audio.value?.pause()
  unregister?.()
})
</script>

<template>
  <div
    ref="root"
    class="flex w-full min-w-56 max-w-80 items-center gap-2.5 py-0.5"
  >
    <button
      type="button"
      class="grid size-10 shrink-0 place-items-center rounded-full bg-black/15 transition-colors hover:bg-black/25"
      :aria-label="playing ? 'To‘xtatish' : 'Ovozni eshitish'"
      @click="toggle"
    >
      <AppIcon
        :name="playing ? 'pause' : 'play'"
        :size="18"
      />
    </button>

    <div class="min-w-0 flex-1">
      <div
        class="flex h-7 cursor-pointer touch-none items-center gap-[2px]"
        role="slider"
        tabindex="0"
        aria-label="Ovoz o‘rni"
        :aria-valuemin="0"
        :aria-valuemax="Math.round(duration)"
        :aria-valuenow="Math.round(currentTime)"
        :aria-valuetext="timeLabel"
        @pointerdown="onWavePointerDown"
        @pointermove="onWavePointerMove"
        @pointerup="onWavePointerUp"
        @pointercancel="onWavePointerUp"
        @keydown="onWaveKeydown"
      >
        <span
          v-for="(peak, index) in bars"
          :key="index"
          class="min-w-0.5 max-w-1 flex-1 rounded-full bg-current transition-opacity"
          :class="(index + 0.5) / bars.length <= progress ? 'opacity-100' : 'opacity-35'"
          :style="{ height: `${Math.round(18 + peak * 82)}%` }"
        />
      </div>

      <div class="mt-0.5 flex items-center gap-1.5 text-[11px] tabular-nums">
        <span class="opacity-75">{{ timeLabel }}</span>
        <span
          v-if="props.unplayed"
          class="size-1.5 rounded-full bg-current"
          :title="props.unplayedTitle"
          :aria-label="props.unplayedTitle"
        />
        <button
          type="button"
          class="ml-auto rounded-full bg-black/15 px-1.5 py-px text-[10.5px] font-bold hover:bg-black/25"
          :aria-label="`Ijro tezligi ${rateLabel}`"
          title="Tezlik: 1x → 1.5x → 2x"
          @click="cycleVoiceRate"
        >
          {{ rateLabel }}
        </button>
      </div>
    </div>

    <audio
      ref="audio"
      class="hidden"
      preload="metadata"
      :src="props.src"
      @play="onPlay"
      @pause="onPause"
      @ended="onEnded"
      @timeupdate="onTimeUpdate"
      @loadedmetadata="onDurationChange"
      @durationchange="onDurationChange"
    />
  </div>
</template>
