<script setup lang="ts">
import { computed, ref, watch } from 'vue'

import { MAX_AUDIO_BYTES } from '@/entities/assignment'
import { AppIcon, BaseButton } from '@/shared/ui'

import { formatDuration, useVoiceRecorder } from '../model/useVoiceRecorder'

/**
 * Ovozli javob yozish paneli (2026-10-29; 2026-12-14 — bir nechta yozuv).
 *
 * Holatlar: bo'sh → yozilmoqda (qizil nuqta, taymer, "To'xtatish") → yana bo'sh.
 *
 * ★ 2026-12-14: har bir yozuv `recorded` hodisasi bilan OTA oynaning `files`
 * ro'yxatiga QO'SHILADI va panel yana "Ovoz yozish" holatiga qaytadi.
 * Sabab: bir darsda 2 ta harf bo'lsa, o'quvchi 3 daqiqaga sig'may qolardi
 * (kurator Kamola, 13-dekabr). Endi har harfni alohida yozadi. Tinglash va
 * o'chirish ro'yxatning o'zida.
 *
 * 🔴 OYNA YOPILSA YOZUV TO'XTAYDI: komponent ota oynadagi
 * `v-if="assignment !== null"` ichida turadi, ya'ni yopilishda yo'q
 * qilinadi va `useVoiceRecorder` mikrofonni qo'yib yuboradi.
 */
const props = withDefaults(
  defineProps<{
    /** Yangi yozuv uchun joy yo'q (`MAX_ATTACHMENTS` to'lgan). */
    disabled?: boolean
    /** Allaqachon nechta yozuv bor — tugma matni uchun ("Yana ovoz yozish"). */
    count?: number
  }>(),
  { disabled: false, count: 0 },
)

/**
 * `busy` — mikrofon ochiq (so'ralmoqda yoki yozilmoqda). Ota oyna shu paytda
 * "Yuborish" ni to'sadi — aks holda chala yozuv javobga kirmay qolardi.
 */
const emit = defineEmits<{ busy: [value: boolean], recorded: [file: File, durationSeconds: number] }>()

/** ~3 daqiqa: bitta harf yoki matn uchun yetarli, hajm esa 10 MB dan ancha kichik. */
const MAX_SECONDS = 180

/** Ekran o'quvchi uchun holat xabari (`aria-live`). */
const announcement = ref('')
/** Ko'rinadigan eslatma — 3 daqiqa tugab yozuv o'zi to'xtaganda. */
const notice = ref<string | null>(null)

const recorder = useVoiceRecorder({
  maxSeconds: MAX_SECONDS,
  maxBytes: MAX_AUDIO_BYTES,
  onRecorded: (result) => {
    emit('recorded', result.file, result.durationSeconds)
    if (recorder.interrupted.value) {
      notice.value = `Ekran o‘chdi yoki boshqa ilovaga o‘tildi — yozuv ${formatDuration(result.durationSeconds)} da to‘xtadi va saqlandi. `
        + 'Tinglab ko‘ring, davomini «Yana ovoz yozish» bilan qo‘shing. Yozayotganda ekranga tegib turing.'
      announcement.value = `Yozuv to‘xtadi: ekran o‘chdi yoki boshqa ilovaga o‘tildi. ${formatDuration(result.durationSeconds)} gacha qismi saqlandi.`
      return
    }
    notice.value = recorder.autoStopped.value
      ? '3 daqiqa tugadi — yozuv saqlandi. Davomini «Yana ovoz yozish» bilan qo‘shing.'
      : null
    announcement.value = recorder.autoStopped.value
      ? `Vaqt chegarasi tugadi, yozuv saqlandi. Davomiyligi ${formatDuration(result.durationSeconds)}. Davomini yangi yozuv qilib qo‘shing.`
      : `Yozuv saqlandi. Davomiyligi ${formatDuration(result.durationSeconds)}.`
  },
})

const isRecording = computed(() => recorder.state.value === 'recording')
const isRequesting = computed(() => recorder.state.value === 'requesting')

watch(
  () => recorder.state.value,
  (state) => {
    if (state === 'recording') announcement.value = 'Yozish boshlandi.'
    emit('busy', state !== 'idle')
  },
)

async function startRecording(): Promise<void> {
  announcement.value = ''
  notice.value = null
  recorder.clearError()
  await recorder.start()
}

const hint = computed(() => {
  if (props.disabled) return 'Fayllar soni to‘lgan.'
  return props.count > 0
    ? 'Har biri 3 daqiqagacha. Ikkinchi harfni yoki davomini alohida yozing.'
    : 'Har biri 3 daqiqagacha. 2 ta harf bo‘lsa — har birini alohida yozing.'
})
</script>

<template>
  <div class="rounded-lg border border-line bg-ink-950 p-3">
    <!-- Bo'sh holat -->
    <div
      v-if="!isRecording"
      class="flex flex-wrap items-center gap-x-3 gap-y-1.5"
    >
      <BaseButton
        variant="secondary"
        size="sm"
        :loading="isRequesting"
        :disabled="props.disabled"
        @click="startRecording"
      >
        <template #icon>
          <AppIcon
            name="mic"
            :size="15"
          />
        </template>
        {{ isRequesting ? 'Mikrofon so‘ralmoqda…' : props.count > 0 ? 'Yana ovoz yozish' : 'Ovoz yozish' }}
      </BaseButton>
      <span
        class="text-[11px] text-dim"
        v-text="hint"
      />
    </div>

    <!-- Yozilmoqda -->
    <div
      v-else
      class="flex items-center gap-3"
    >
      <span
        class="size-2.5 shrink-0 animate-pulse rounded-full bg-red-400 motion-reduce:animate-none"
        aria-hidden="true"
      />
      <span class="text-xs font-medium text-slate-200">Yozilmoqda</span>
      <span
        class="text-xs tabular-nums text-slate-400"
        role="timer"
        :aria-label="`O‘tgan vaqt ${formatDuration(recorder.elapsedSeconds.value)}`"
      >
        {{ formatDuration(recorder.elapsedSeconds.value) }} / {{ formatDuration(MAX_SECONDS) }}
      </span>
      <BaseButton
        class="ml-auto"
        variant="danger"
        size="sm"
        @click="recorder.stop"
      >
        <template #icon>
          <AppIcon
            name="pause"
            :size="15"
          />
        </template>
        To‘xtatish
      </BaseButton>
    </div>

    <p
      v-if="notice !== null && recorder.errorMessage.value === null"
      class="mt-2 text-[11px] leading-relaxed text-amber-300"
      role="status"
      v-text="notice"
    />
    <p
      v-if="recorder.errorMessage.value !== null"
      class="mt-2 text-[11px] leading-relaxed text-rose-400"
      role="alert"
      v-text="recorder.errorMessage.value"
    />

    <span
      class="sr-only"
      aria-live="polite"
      v-text="announcement"
    />
  </div>
</template>
