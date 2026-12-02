<script setup lang="ts">
import { computed, ref } from 'vue'
import { useRoute } from 'vue-router'

import { useAuthStore } from '@/features/auth/model/auth.store'
import { BroadcastDialog, TeacherInbox } from '@/features/teacher-inbox'
import { AppIcon, BaseButton, PageHeader } from '@/shared/ui'

/**
 * "Savollar" — eski `teacher.html` dagi `#dm-hub` ("O'quvchilar savollari").
 *
 * ★ SERVER QOIDASI (bu yerda TAKRORLANMAYDI, faqat TUSHUNTIRILADI): shaxsiy
 * yozishma KURATOR ↔ O'QUVCHI juftligi uchun. `CuratorDirectory` xodimning
 * suhbatlarini `AssistantId` bo'yicha (yoki uning kurator guruhiga
 * bog'langan guruhlar bo'yicha) tanlaydi — ustoz `TeacherId` sifatida bu
 * ro'yxatga KIRMAYDI va bo'sh massiv oladi (403 emas).
 *
 * Eski ilovada ham shunday edi: "Savollar" bandi faqat
 * `{% if user.role == 'assistant' %}` shartida ko'rinardi. v2 menyusi uni
 * ustozga ham ko'rsatadi (`entities/user/model/navigation.ts` — bu vazifada
 * tegilmaydigan fayl), shuning uchun bo'sh holat SABABINI aytadi.
 */
const auth = useAuthStore()
const route = useRoute()
const initialPeerId = computed(() => {
  const value = Number(route.query.peer)
  return Number.isInteger(value) && value > 0 ? value : null
})

/** Bitta ovoz/matnni bir nechta o'quvchiga (2026-12-02). */
const broadcastOpen = ref(false)

const emptyHint = computed(() =>
  auth.role === 'Teacher'
    ? 'Shaxsiy yozishmani yordamchi ustoz olib boradi. Guruhingizga yordamchi ustoz biriktirilgach, o‘quvchilar savoli unga tushadi.'
    : 'Guruhingizga o‘quvchi qo‘shilgach, u shu yerda ko‘rinadi.',
)
</script>

<template>
  <div>
    <PageHeader
      title="Suhbatlar"
      subtitle="Har o‘quvchi bilan shaxsiy yozishma — matn, rasm, ovoz. Ovozli xabar ostidagi «Ovozli izoh» bilan xatolarni ovoz bilan ko‘rsating."
    >
      <template #actions>
        <BaseButton
          v-if="auth.role !== 'Teacher'"
          variant="secondary"
          size="sm"
          @click="broadcastOpen = true"
        >
          <AppIcon
            name="users"
            :size="15"
          />
          Bir nechta o‘quvchiga
        </BaseButton>
      </template>
    </PageHeader>
    <BroadcastDialog
      :open="broadcastOpen"
      @close="broadcastOpen = false"
    />
    <TeacherInbox
      :empty-hint="emptyHint"
      :initial-peer-id="initialPeerId"
    />
  </div>
</template>
