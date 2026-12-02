<script setup lang="ts">
import { useQuery } from '@tanstack/vue-query'
import { computed } from 'vue'

import { fetchVoiceQuota } from '@/entities/direct-message'
import { VoiceRecordButton } from '@/shared/ui'

/**
 * ════════════════════════════════════════════════════════════════════════
 *  OVOZLI XABAR TUGMASI — yozishma uchun (24/7 chat, 2026-11-18)
 * ════════════════════════════════════════════════════════════════════════
 *
 * Yozish UX'i (bosib turish / surib bekor qilish / qulf) umumiy
 * `shared/ui/VoiceRecordButton.vue` da (2026-12-02). Bu yerda faqat
 * yozishmaga xos qism — o'quvchining kunlik limiti.
 */
const props = withDefaults(defineProps<{ disabled?: boolean }>(), { disabled: false })
const emit = defineEmits<{ recorded: [file: File, durationSeconds: number] }>()

/** Xodim uchun — 5 daqiqagacha (savol-javob uchun yetarli, fayl yengil). */
const STAFF_MAX_SECONDS = 300
const MAX_BYTES = 8 * 1024 * 1024

/*
  ★ O'QUVCHI LIMITI (2026-11-18): kuniga `perDay` ta, har biri `maxSeconds`
  gacha — admin sozlamasi, server ham tekshiradi.
*/
const quota = useQuery({
  queryKey: ['dm', 'voice-quota'],
  queryFn: ({ signal }) => fetchVoiceQuota({ signal }),
  staleTime: 30_000,
})
const maxSeconds = computed(() =>
  quota.data.value?.perDay != null ? quota.data.value.maxSeconds : STAFF_MAX_SECONDS,
)
const blockedReason = computed(() => {
  const q = quota.data.value
  return q?.perDay != null && q.usedToday >= q.perDay
    ? 'Bugungi ovozli xabar limiti tugadi — ertaga yana yubora olasiz'
    : null
})
</script>

<template>
  <VoiceRecordButton
    :max-seconds="maxSeconds"
    :max-bytes="MAX_BYTES"
    :disabled="props.disabled"
    :blocked-reason="blockedReason"
    @recorded="(file, seconds) => emit('recorded', file, seconds)"
  />
</template>
