<script setup lang="ts">
import { computed, ref, watch } from 'vue'

import { fetchDirectMessageAttachment, markAttachmentListened } from '@/entities/direct-message'
import { useProtectedBlobUrl } from '@/features/lesson-media'
import { saveBlob } from '@/shared/lib/download'
import { useInViewOnce } from '@/shared/lib/useInViewOnce'
import { formatFileSize } from '@/shared/lib/text'
import type { DirectMessageAttachmentDto } from '@/shared/types'
import { AppIcon, BaseSpinner, VoicePlayer } from '@/shared/ui'

/**
 * Shaxsiy yozishma xabariga biriktirilgan BITTA fayl (2026-08-17) —
 * `features/group-chat/ui/ChatAttachment.vue` bilan AYNI naqsh (sabab
 * o'sha komponent izohida). Ikkinchi nusxa yaratildi, chunki fayl ikkita
 * MUSTAQIL manbadan olinadi (`/group-chat/attachments/{id}` va
 * `/messages/attachments/{id}`) — bitta umumiy komponent ikkalasiga ham
 * fetch funksiyasini PROP qilib berishni talab qilardi, bu esa foydasi
 * yo'q qo'shimcha qatlam bo'lardi (ikkalasi ham kichik va barqaror).
 */
const props = withDefaults(
  defineProps<{
    attachment: DirectMessageAttachmentDto
    zoomable?: boolean
    flush?: boolean
    /** Rasm ustida «Tahrirlash» tugmasi (24/7 chat, 2026-11-18). */
    editable?: boolean
    /** Ovoz ostida «Ovozli izoh» tugmasi — kurator uchun (2026-11-18). */
    reviewable?: boolean
    /**
     * Xabar MENIKI-mi (2026-12-02). Ovozda "eshitildi" belgisi uchun:
     * o'zimniki — suhbatdosh eshitganmi; uniki — men eshitganmanmi.
     */
    mine?: boolean
    /** Eshitilganini serverga yozish (zaxira kurator o'qish rejimida — yo'q). */
    trackListened?: boolean
  }>(),
  {
    zoomable: true,
    flush: false,
    editable: false,
    reviewable: false,
    mine: false,
    trackListened: true,
  },
)

const emit = defineEmits<{
  zoom: [url: string]
  edit: [blob: Blob, fileName: string]
  review: [blob: Blob]
}>()

function review(): void {
  const blob = file.blob.value
  if (blob !== null) emit('review', blob)
}

function edit(): void {
  const blob = file.blob.value
  if (blob !== null) emit('edit', blob, displayName.value)
}

/*
  ★ 2026-12-07: fayl faqat xabar ekranga yaqinlashganda yuklanadi va telefonda
  saqlanadi — chat har ochilganda hamma narsa qayta yuklanmaydi.
*/
const root = ref<HTMLElement | null>(null)
const inView = useInViewOnce(root)

const file = useProtectedBlobUrl(
  'direct-message-attachment',
  () => props.attachment.id,
  (id, options) => fetchDirectMessageAttachment(id, options),
  { persist: true, active: () => inView.value },
)

const isImage = computed(() => props.attachment.kind === 'Image')
const isAudio = computed(() => props.attachment.kind === 'Audio')

/*
  ★ "ESHITILDI" (Telegram naqshi, 2026-12-02). Nuqta — ovoz hali
  eshitilmagan: o'z xabarimda suhbatdosh eshitmagan, unikida men eshitmaganman.
  Men eshitsam nuqta DARHOL yo'qoladi va server yoziladi (sahifa 15 soniyada
  yangilanganda ham saqlanib qoladi).
*/
const heardLocally = ref(false)
watch(() => props.attachment.id, () => { heardLocally.value = false })

const unplayed = computed(() =>
  isAudio.value && !heardLocally.value && (props.attachment.listenedAt ?? null) === null,
)

const unplayedTitle = computed(() =>
  props.mine ? 'Suhbatdosh hali eshitmagan' : 'Siz hali eshitmagansiz',
)

function onPlayed(): void {
  if (props.mine || heardLocally.value) return
  heardLocally.value = true
  if (props.trackListened && (props.attachment.listenedAt ?? null) === null) {
    markAttachmentListened(props.attachment.id).catch(() => {
      // Tarmoq xatosi — belgi keyingi ijroda qayta yuboriladi.
      heardLocally.value = false
    })
  }
}

const displayName = computed(
  () => props.attachment.fileName ?? file.fileName.value,
)

function download(): void {
  const blob = file.blob.value
  if (blob === null) return
  saveBlob(blob, displayName.value)
}

function openZoom(): void {
  if (file.url.value !== null) emit('zoom', file.url.value)
}
</script>

<template>
  <div
    ref="root"
    :class="props.flush ? '' : 'mt-1 first:mt-0'"
  >
    <div
      v-if="file.isPending.value"
      class="flex items-center gap-2 rounded-lg bg-black/10 px-2.5 py-3 text-[11px]"
      :class="'text-current opacity-70'"
    >
      <BaseSpinner size="sm" />
      Yuklanmoqda…
    </div>

    <button
      v-else-if="file.errorMessage.value !== null"
      type="button"
      class="flex w-full items-center gap-1.5 rounded-lg bg-black/10 px-2.5 py-2 text-left text-[11px] opacity-80"
      @click="file.refetch()"
    >
      <AppIcon
        name="refresh"
        :size="12"
      />
      Fayl ochilmadi — qayta urinish
    </button>

    <template v-else-if="file.url.value !== null">
      <button
        v-if="isImage && props.editable"
        type="button"
        class="mb-1 inline-flex items-center gap-1 rounded-md bg-black/30 px-2 py-1 text-[11px] font-semibold hover:bg-black/40"
        title="Rasm ustida belgilab, qayta yuborish"
        @click="edit"
      >
        <AppIcon
          name="edit"
          :size="12"
        />
        Tahrirlash
      </button>
      <button
        v-if="isImage && props.zoomable"
        type="button"
        class="block w-full cursor-zoom-in overflow-hidden"
        :class="props.flush ? '' : 'rounded-lg'"
        title="Kattalashtirish"
        @click="openZoom"
      >
        <img
          :src="file.url.value"
          :alt="displayName"
          class="max-h-72 w-full bg-ink-900 object-contain"
        >
      </button>

      <img
        v-else-if="isImage"
        :src="file.url.value"
        :alt="displayName"
        class="max-h-72 w-full bg-ink-900 object-contain"
        :class="props.flush ? '' : 'rounded-lg'"
      >

      <VoicePlayer
        v-else-if="isAudio"
        :src="file.url.value"
        :cache-key="`dm-${props.attachment.id}`"
        :duration-sec="props.attachment.durationSec"
        :unplayed="unplayed"
        :unplayed-title="unplayedTitle"
        @played="onPlayed"
      />
      <button
        v-if="isAudio && props.reviewable"
        type="button"
        class="mt-1 inline-flex items-center gap-1 rounded-md bg-black/30 px-2 py-1 text-[11px] font-semibold hover:bg-black/40"
        title="Ovozni eshitib, kerakli joylarda ovozli izoh qo‘shish"
        @click="review"
      >
        <AppIcon
          name="mic"
          :size="12"
        />
        Ovozli izoh
      </button>

      <!--
        ⚠️ `v-else` EMAS (2026-12-02): u yuqoridagi «Ovozli izoh» tugmasiga
        bog'lanib qolgan edi va yuklab olish qatori rasm va ovoz ostida ham
        chiqardi. Hujjat qatori — faqat rasm/ovoz bo'lmagan fayl uchun.
      -->
      <button
        v-if="!isImage && !isAudio"
        type="button"
        class="flex w-full items-center gap-2 rounded-lg bg-black/10 px-2.5 py-2 text-left transition-opacity hover:opacity-80"
        @click="download"
      >
        <AppIcon
          name="download"
          :size="16"
        />
        <span class="min-w-0 flex-1">
          <span
            class="block truncate text-[12.5px] font-semibold"
            v-text="displayName"
          />
          <span
            class="block text-[10.5px] tabular-nums opacity-70"
            v-text="formatFileSize(props.attachment.sizeBytes)"
          />
        </span>
      </button>
    </template>
  </div>
</template>
