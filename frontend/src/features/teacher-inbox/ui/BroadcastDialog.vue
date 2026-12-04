<script setup lang="ts">
import { useQuery, useQueryClient } from '@tanstack/vue-query'
import { computed, onBeforeUnmount, ref, watch } from 'vue'

import { DM_BODY_MAX, fetchConversations, sendDirectMessage } from '@/entities/direct-message'
import { sendDirectMessageAttachments } from '@/features/direct-message'
import { toUserMessage } from '@/shared/api'
import { showToast } from '@/shared/lib/useToast'
import type { ConversationDto } from '@/shared/types'
import { AppIcon, BaseButton, BaseModal, VoicePlayer, VoiceRecordButton } from '@/shared/ui'

/**
 * ════════════════════════════════════════════════════════════════════════
 *  BIR NECHTA O'QUVCHIGA YUBORISH (2026-12-02)
 * ════════════════════════════════════════════════════════════════════════
 *
 * Yordamchi ustoz so'rovi: "bitta ovozni bir necha o'quvchiga yuborish".
 * Bir marta yoziladi (ovoz va/yoki matn), tanlangan har bir o'quvchiga
 * ALOHIDA shaxsiy xabar bo'lib boradi — o'quvchi uni o'z chatida ko'radi va
 * javobi faqat yordamchi ustozga keladi (guruh chati emas).
 *
 * ★ SERVERDA O'ZGARISH YO'Q: har o'quvchiga oddiy yuborish so'rovi ketma-ket
 *   chaqiriladi. Biri xato bersa, qolganlari to'xtamaydi — oxirida kimga
 *   yetmagani ro'yxat bo'lib chiqadi.
 */
const props = withDefaults(
  defineProps<{
    open: boolean
    /** Chatdagi ovozni ulashish (2026-12-04): oyna shu ovoz bilan ochiladi. */
    initialVoice?: { file: File, durationSec: number } | null
  }>(),
  { initialVoice: null },
)
const emit = defineEmits<{ close: [] }>()

const queryClient = useQueryClient()

const VOICE_MAX_SECONDS = 300
const VOICE_MAX_BYTES = 8 * 1024 * 1024

const conversationsQuery = useQuery({
  queryKey: ['dm', 'conversations'],
  queryFn: ({ signal }) => fetchConversations({ signal }),
  enabled: computed(() => props.open),
})

const students = computed<ConversationDto[]>(() =>
  (conversationsQuery.data.value ?? [])
    .filter((c) => c.peerRole === 'Student')
    .slice()
    .sort((a, b) => (a.peerName ?? '').localeCompare(b.peerName ?? '')),
)

const groups = computed(() =>
  [...new Set(students.value.map((s) => s.groupName).filter((g): g is string => g !== null))]
    .sort((a, b) => a.localeCompare(b)),
)

const search = ref('')
const groupFilter = ref('')
const selected = ref<Set<number>>(new Set())

const visible = computed(() => {
  const term = search.value.trim().toLocaleLowerCase()
  return students.value.filter((s) =>
    (groupFilter.value === '' || s.groupName === groupFilter.value)
    && (term === '' || (s.peerName ?? '').toLocaleLowerCase().includes(term)))
})

const allVisibleSelected = computed(() =>
  visible.value.length > 0 && visible.value.every((s) => selected.value.has(s.peerId)),
)

function toggle(peerId: number): void {
  const next = new Set(selected.value)
  if (next.has(peerId)) next.delete(peerId)
  else next.add(peerId)
  selected.value = next
}

function toggleVisible(): void {
  const next = new Set(selected.value)
  if (allVisibleSelected.value) visible.value.forEach((s) => next.delete(s.peerId))
  else visible.value.forEach((s) => next.add(s.peerId))
  selected.value = next
}

/* ------------------------------------------------------------------ mazmun */

const body = ref('')
const voice = ref<{ file: File, durationSec: number, url: string } | null>(null)

function onRecorded(file: File, durationSec: number): void {
  dropVoice()
  voice.value = { file, durationSec, url: URL.createObjectURL(file) }
}

function dropVoice(): void {
  if (voice.value !== null) URL.revokeObjectURL(voice.value.url)
  voice.value = null
}

onBeforeUnmount(dropVoice)

/* ---------------------------------------------------------------- yuborish */

const sending = ref(false)
const sentCount = ref(0)
const sendingTotal = ref(0)
const failures = ref<{ name: string, reason: string }[]>([])

const canSend = computed(() =>
  !sending.value
  && selected.value.size > 0
  && (voice.value !== null || body.value.trim().length > 0),
)

async function send(): Promise<void> {
  if (!canSend.value) return
  sending.value = true
  sendingTotal.value = selected.value.size
  sentCount.value = 0
  failures.value = []

  const text = body.value.trim()
  const targets = students.value.filter((s) => selected.value.has(s.peerId))

  for (const target of targets) {
    try {
      if (voice.value !== null) {
        await sendDirectMessageAttachments({
          peerId: target.peerId,
          files: [voice.value.file],
          body: text,
          durationSec: voice.value.durationSec,
        })
      } else {
        await sendDirectMessage(target.peerId, { body: text, moduleLessonId: null })
      }
      sentCount.value += 1
      // Yetib borgani tanlovdan chiqadi — qayta bosilsa faqat qolganlarga ketadi.
      const next = new Set(selected.value)
      next.delete(target.peerId)
      selected.value = next
    } catch (error) {
      failures.value = [...failures.value, { name: target.peerName ?? `#${target.peerId}`, reason: toUserMessage(error) }]
    }
  }

  sending.value = false
  void queryClient.invalidateQueries({ queryKey: ['dm'] })

  const total = targets.length
  if (failures.value.length === 0) {
    showToast(`${total} ta o‘quvchiga yuborildi`)
    emit('close')
  }
}

watch(
  () => props.open,
  (open) => {
    if (!open) return
    search.value = ''
    groupFilter.value = ''
    selected.value = new Set()
    body.value = ''
    dropVoice()
    if (props.initialVoice !== null) {
      voice.value = {
        ...props.initialVoice,
        url: URL.createObjectURL(props.initialVoice.file),
      }
    }
    sentCount.value = 0
    failures.value = []
  },
)

function close(): void {
  if (!sending.value) emit('close')
}
</script>

<template>
  <BaseModal
    :open="props.open"
    title="Bir nechta o‘quvchiga yuborish"
    @close="close"
  >
    <div class="space-y-4">
      <!-- 1. Kimga -->
      <section>
        <div class="mb-2 flex flex-wrap items-center gap-2">
          <input
            v-model="search"
            type="search"
            class="zn-input min-h-10 min-w-0 flex-1"
            placeholder="Ism bo‘yicha qidirish"
            aria-label="O‘quvchini qidirish"
          >
          <select
            v-if="groups.length > 1"
            v-model="groupFilter"
            class="zn-input min-h-10 w-auto"
            aria-label="Guruh"
          >
            <option value="">
              Barcha guruhlar
            </option>
            <option
              v-for="group in groups"
              :key="group"
              :value="group"
            >
              {{ group }}
            </option>
          </select>
        </div>

        <div class="mb-1.5 flex items-center justify-between text-xs text-dim">
          <button
            type="button"
            class="font-semibold text-brand-300 hover:underline disabled:opacity-50"
            :disabled="visible.length === 0"
            @click="toggleVisible"
          >
            {{ allVisibleSelected ? 'Belgilashni olib tashlash' : `Hammasini belgilash (${visible.length})` }}
          </button>
          <span class="tabular-nums">{{ selected.size }} ta tanlandi</span>
        </div>

        <ul class="max-h-56 overflow-y-auto rounded-lg border border-line">
          <li
            v-if="conversationsQuery.isPending.value"
            class="px-3 py-4 text-center text-sm text-dim"
          >
            Yuklanmoqda…
          </li>
          <li
            v-else-if="visible.length === 0"
            class="px-3 py-4 text-center text-sm text-dim"
          >
            O‘quvchi topilmadi
          </li>
          <li
            v-for="student in visible"
            :key="student.peerId"
            class="border-b border-line last:border-b-0"
          >
            <label class="flex cursor-pointer items-center gap-3 px-3 py-2 hover:bg-ink-800">
              <input
                type="checkbox"
                class="size-4 accent-brand-500"
                :checked="selected.has(student.peerId)"
                @change="toggle(student.peerId)"
              >
              <span class="min-w-0 flex-1 truncate text-sm text-slate-100">{{ student.peerName ?? 'Nomsiz' }}</span>
              <span
                v-if="student.groupName !== null"
                class="shrink-0 text-[11px] text-dim"
              >{{ student.groupName }}</span>
            </label>
          </li>
        </ul>
      </section>

      <!-- 2. Nima -->
      <section class="space-y-2">
        <textarea
          v-model="body"
          class="zn-input min-h-20 w-full resize-none"
          :maxlength="DM_BODY_MAX"
          placeholder="Matn (ixtiyoriy, ovoz bilan birga ketadi)"
        />

        <div class="flex items-center gap-3">
          <div
            v-if="voice !== null"
            class="flex min-w-0 flex-1 items-center gap-2 rounded-xl bg-brand-500 px-3 py-1.5 text-on-brand"
          >
            <VoicePlayer
              :src="voice.url"
              :cache-key="`broadcast-${voice.url}`"
              :duration-sec="voice.durationSec"
            />
            <button
              type="button"
              class="grid size-8 shrink-0 place-items-center rounded-full hover:bg-black/20"
              aria-label="Ovozni o‘chirish"
              title="Ovozni o‘chirib, qayta yozish"
              @click="dropVoice"
            >
              <AppIcon
                name="trash"
                :size="16"
              />
            </button>
          </div>
          <p
            v-else
            class="flex-1 text-xs text-dim"
          >
            Ovozli xabar yozing — mikrofonni bosib turing yoki bir marta bosing.
          </p>
          <VoiceRecordButton
            v-if="voice === null"
            :max-seconds="VOICE_MAX_SECONDS"
            :max-bytes="VOICE_MAX_BYTES"
            :disabled="sending"
            @recorded="onRecorded"
          />
        </div>
      </section>

      <p
        v-if="sending"
        class="text-sm text-slate-300"
        role="status"
      >
        Yuborilmoqda… {{ sentCount }} / {{ sendingTotal }}
      </p>

      <div
        v-if="!sending && failures.length > 0"
        class="rounded-lg border border-rose-500/40 bg-rose-500/10 p-3 text-sm"
        role="alert"
      >
        <p class="font-semibold text-rose-200">
          {{ sentCount }} ta yuborildi, {{ failures.length }} ta o‘quvchiga yetmadi:
        </p>
        <ul class="mt-1 list-disc pl-5 text-rose-100/90">
          <li
            v-for="failure in failures"
            :key="failure.name"
          >
            {{ failure.name }} — {{ failure.reason }}
          </li>
        </ul>
      </div>
    </div>

    <template #footer>
      <BaseButton
        variant="secondary"
        :disabled="sending"
        @click="close"
      >
        Yopish
      </BaseButton>
      <BaseButton
        :loading="sending"
        :disabled="!canSend"
        @click="send"
      >
        {{ selected.size > 0 ? `${selected.size} ta o‘quvchiga yuborish` : 'Yuborish' }}
      </BaseButton>
    </template>
  </BaseModal>
</template>
