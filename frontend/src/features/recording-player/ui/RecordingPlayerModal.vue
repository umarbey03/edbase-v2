<script setup lang="ts">
import { computed, ref } from 'vue'

import { BaseButton, BaseModal } from '@/shared/ui'

import RecordingVideo from './RecordingVideo.vue'

/**
 * Yozuv pleyeri.
 *
 * ★ ESKI ILOVADAN AYNAN (`academic.html`, 6383–6401-qatorlar): oyna sarlavhasi
 * "Dars yozuvi", ichida `controls playsinline` bilan `<video>`, pastda
 * "⏱️ Tezlik:" va 1.0x / 1.25x / 1.5x / 2.0x tugmalari hamda "Yopish".
 * Tezlik tugmalari o'quvchilar uchun eng ko'p ishlatiladigan imkoniyat edi —
 * dars 80 daqiqa, 1.5x da uni qayta ko'rish real vaqt talab qiladi.
 *
 * ESKISIDAN FARQ: `v.src = j.url` darhol qo'yilardi va manzil eskirsa video
 * jimgina to'xtardi. Bu yerda `error` hodisasi ushlanadi va manzil BIR MARTA
 * qayta so'ralib, ko'rilgan vaqt tiklanadi (`currentTime`) — presigned havola
 * 15 daqiqada eskiraydi, 80 daqiqalik darsni esa hech kim 15 daqiqada
 * ko'rmaydi.
 *
 * ════════════════════════════════════════════════════════════════════════
 *  SUV BELGISI (talab R8) — U NIMA QILADI VA NIMA QILMAYDI
 * ════════════════════════════════════════════════════════════════════════
 *
 * Loyiha egasining talabi: *"videoning ichida studentning telefon raqami
 * har bir student uchun uning o'ziniki videoning ustidan aylanib yurishi
 * kerak, xavfsizlik masalasi uchun"*.
 *
 * ✅ NIMAGA YARAYDI: ekranni yozib olib tarqatishni TIYADI. Yozuvda
 *    tarqatuvchining raqami ko'rinib turadi, ya'ni "kim tarqatgan" degan
 *    savol arzon javob topadi. Amalda to'siq ham SHU — tarqatishlarning
 *    ko'pchiligi o'ylamasdan qilingan qayta yuborish.
 *
 * 🔴 NIMAGA YARAMAYDI — VA BUNI KAM BAHOLAMANG: bu DOM/CSS qatlami, u
 *    videoning O'ZIGA kuymaydi. Yozuv presigned S3 manzili bilan
 *    beriladi (`useRecordingLink` izohi), ya'ni:
 *      • brauzerning "Network" panelidan manzilni nusxalab olish 15
 *        daqiqa ichida TOZA faylni beradi;
 *      • DevTools'da overlay elementini o'chirish bir bosish.
 *    Ya'ni QAT'IY QARORLI odamni bu to'xtatmaydi. To'xtatadigan yagona
 *    yechim — serverda har ko'ruvchi uchun alohida transkod (burn-in), u
 *    esa ombor hajmini KO'RUVCHILAR SONIGA ko'paytiradi. Loyiha egasi
 *    ataylab DOM qatlamini tanladi.
 *
 * Bu izoh ATAYLAB shu yerda: kelajakda kimdir "video himoyalangan" deb
 * hisoblab, yozuvlarga nisbatan yumshoqroq qoida joriy qilmasligi kerak.
 */
const props = defineProps<{
  /** `null` — oyna yopiq. Ochilganda yozuv id'si beriladi. */
  recordingId: number | null
  title: string
}>()

const emit = defineEmits<{ close: [] }>()

/*
  2026-11-30: pleyerning o'zi (havola, qayta urinish, suv belgisi)
  `RecordingVideo.vue` ga ko'chdi — tahlil ish maydoni ham AYNI pleyerni
  ishlatadi. Bu oyna endi faqat ramka + tezlik tugmalari.
*/
const player = ref<InstanceType<typeof RecordingVideo> | null>(null)

/** Eski ilovadagi to'rtta tezlik — yorliqlar AYNAN o'sha ko'rinishda. */
const SPEEDS: readonly { value: number; label: string }[] = [
  { value: 1, label: '1.0x' },
  { value: 1.25, label: '1.25x' },
  { value: 1.5, label: '1.5x' },
  { value: 2, label: '2.0x' },
]
const speed = computed(() => player.value?.speed ?? 1)
</script>

<template>
  <BaseModal
    :open="props.recordingId !== null"
    :title="props.title.length > 0 ? props.title : 'Dars yozuvi'"
    wide
    @close="emit('close')"
  >
    <RecordingVideo
      v-if="props.recordingId !== null"
      ref="player"
      :recording-id="props.recordingId"
    />

    <template #footer>
      <div class="flex flex-1 flex-wrap items-center gap-2">
        <span class="text-xs font-semibold text-slate-400">⏱️ Tezlik:</span>
        <BaseButton
          v-for="option in SPEEDS"
          :key="option.value"
          size="sm"
          :variant="speed === option.value ? 'primary' : 'ghost'"
          @click="player?.setSpeed(option.value)"
        >
          {{ option.label }}
        </BaseButton>
      </div>
      <BaseButton
        size="sm"
        variant="secondary"
        @click="emit('close')"
      >
        Yopish
      </BaseButton>
    </template>
  </BaseModal>
</template>
