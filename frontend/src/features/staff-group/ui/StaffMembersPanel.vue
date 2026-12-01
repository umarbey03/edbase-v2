<script setup lang="ts">
/**
 * USTOZLAR GURUHINING TINGLOVCHILARI (2026-11-30).
 *
 * Metodist darsini ustoz va kuratorlar tinglaydi. Ro'yxat o'quvchi
 * a'zoligidan ALOHIDA (serverda `StaffGroupMember`) — to'lov, ball va
 * o'quvchi hisobotlari bu odamlarni ko'rmaydi.
 */
import { useMutation, useQuery, useQueryClient } from '@tanstack/vue-query'
import { computed, ref } from 'vue'

import { roleLabel } from '@/entities/user'
import { toUserMessage } from '@/shared/api'
import { formatDateWithYear } from '@/shared/lib/datetime'
import { useConfirm } from '@/shared/lib/useConfirm'
import { showToast } from '@/shared/lib/useToast'
import { AppIcon, BaseBadge, BaseButton, BaseCard, DataStatus, IconButton } from '@/shared/ui'

import {
  addStaffMember,
  fetchStaffCandidates,
  fetchStaffMembers,
  removeStaffMember,
} from '../api/staff-group-api'

const props = defineProps<{
  groupId: number
  /** O'quv bo'limi, admin yoki guruhning o'z metodisti. */
  canManage: boolean
}>()

const queryClient = useQueryClient()
const confirm = useConfirm()

const membersKey = computed(() => ['staff-members', props.groupId] as const)

const membersQuery = useQuery({
  queryKey: membersKey,
  queryFn: ({ signal }) => fetchStaffMembers(props.groupId, { signal }),
})

const members = computed(() => membersQuery.data.value ?? [])
const membersError = computed(() =>
  membersQuery.error.value !== null ? toUserMessage(membersQuery.error.value) : null,
)

/* ------------------------------------------------------------- qo'shish */

const adding = ref(false)
const search = ref('')

const candidatesQuery = useQuery({
  queryKey: computed(() => ['staff-members', props.groupId, 'candidates', search.value] as const),
  queryFn: ({ signal }) => fetchStaffCandidates(props.groupId, search.value, { signal }),
  enabled: computed(() => adding.value && props.canManage),
})

const candidates = computed(() => candidatesQuery.data.value ?? [])

const addMutation = useMutation({
  mutationFn: (userId: number) => addStaffMember(props.groupId, userId),
  onSuccess: async (member) => {
    showToast(`${member.fullName} qo‘shildi`, 'success')
    await queryClient.invalidateQueries({ queryKey: ['staff-members', props.groupId] })
  },
  onError: (error) => showToast(toUserMessage(error), 'error'),
})

const removeMutation = useMutation({
  mutationFn: (userId: number) => removeStaffMember(props.groupId, userId),
  onSuccess: async () => {
    await queryClient.invalidateQueries({ queryKey: ['staff-members', props.groupId] })
  },
  onError: (error) => showToast(toUserMessage(error), 'error'),
})

async function remove(userId: number, name: string): Promise<void> {
  const ok = await confirm({
    title: 'Tinglovchini olib tashlash',
    message: `${name} bu guruh darslariga endi kira olmaydi. O‘tgan darslardagi davomati saqlanadi.`,
    confirmLabel: 'Olib tashlash',
    tone: 'danger',
  })
  if (ok) removeMutation.mutate(userId)
}
</script>

<template>
  <BaseCard
    title="Tinglovchilar"
    :subtitle="`${members.length} ta ustoz va yordamchi ustoz`"
  >
    <template
      v-if="canManage"
      #actions
    >
      <BaseButton
        size="sm"
        :variant="adding ? 'secondary' : 'primary'"
        @click="adding = !adding"
      >
        <AppIcon
          :name="adding ? 'close' : 'plus'"
          :size="14"
        />
        {{ adding ? 'Yopish' : 'Qo‘shish' }}
      </BaseButton>
    </template>

    <div
      v-if="adding && canManage"
      class="mb-4 rounded-xl border border-line p-3"
    >
      <label class="relative block">
        <AppIcon
          name="search"
          :size="14"
          class="pointer-events-none absolute left-3 top-1/2 -translate-y-1/2 text-slate-400"
        />
        <input
          v-model="search"
          class="zn-input pl-8"
          placeholder="Ustoz yoki yordamchi ustoz ismi"
          aria-label="Ustoz yoki yordamchi ustoz qidirish"
        >
      </label>

      <ul class="mt-2 max-h-64 divide-y divide-line overflow-y-auto">
        <li
          v-for="item in candidates"
          :key="item.userId"
          class="flex items-center justify-between gap-3 py-2"
        >
          <div class="min-w-0">
            <p class="truncate text-sm font-medium">
              {{ item.fullName }}
            </p>
            <p class="text-xs text-slate-400">
              {{ roleLabel(item.role) }}
            </p>
          </div>
          <BaseButton
            size="sm"
            variant="secondary"
            :loading="addMutation.isPending.value && addMutation.variables.value === item.userId"
            @click="addMutation.mutate(item.userId)"
          >
            Qo‘shish
          </BaseButton>
        </li>
        <li
          v-if="!candidatesQuery.isPending.value && candidates.length === 0"
          class="py-3 text-center text-sm text-slate-400"
        >
          Qo‘shiladigan ustoz yoki yordamchi ustoz topilmadi.
        </li>
      </ul>
    </div>

    <DataStatus
      :pending="membersQuery.isPending.value"
      :error="membersError"
      :empty="members.length === 0"
      empty-title="Hali tinglovchi yo‘q"
      empty-text="Darsga qatnashadigan ustoz va yordamchi ustozlarni qo‘shing."
      empty-icon="users"
    >
      <ul class="divide-y divide-line">
        <li
          v-for="member in members"
          :key="member.userId"
          class="flex items-center justify-between gap-3 py-2.5"
        >
          <div class="min-w-0">
            <p class="truncate text-sm font-medium">
              {{ member.fullName }}
            </p>
            <p class="text-xs text-slate-400">
              Qo‘shilgan: {{ formatDateWithYear(member.addedAt) }}
            </p>
          </div>
          <div class="flex shrink-0 items-center gap-2">
            <BaseBadge :tone="member.role === 'Assistant' ? 'assistant' : 'teacher'">
              {{ roleLabel(member.role) }}
            </BaseBadge>
            <IconButton
              v-if="canManage"
              icon="trash"
              :label="`${member.fullName} ni olib tashlash`"
              @click="remove(member.userId, member.fullName)"
            />
          </div>
        </li>
      </ul>
    </DataStatus>
  </BaseCard>
</template>
