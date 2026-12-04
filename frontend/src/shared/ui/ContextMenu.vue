<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, ref, watch } from 'vue'

import AppIcon from './AppIcon.vue'
import type { ContextMenuItem } from './context-menu'

/**
 * ════════════════════════════════════════════════════════════════════════
 *  XABAR MENYUSI — Telegram naqshi (2026-12-04)
 * ════════════════════════════════════════════════════════════════════════
 *
 * Xabar ustida uzoq bosish (telefon) yoki o'ng tugma (kompyuter) bilan
 * ochiladi. Ilgari telefon o'zining matn menyusini (Копировать / Поделиться)
 * chiqarardi va u ovozli xabar bilan hech narsa qila olmasdi.
 *
 * ★ Ekran chetidan chiqib ketmaydi; tashqariga bosish, ESC yoki aylantirish
 *   — yopadi.
 */
const props = defineProps<{
  /** Ekran koordinatasi; `null` — yopiq. */
  at: { x: number, y: number } | null
  items: readonly ContextMenuItem[]
}>()

const emit = defineEmits<{ select: [key: string], close: [] }>()

const menu = ref<HTMLElement | null>(null)
const position = ref({ left: 0, top: 0 })

const open = computed(() => props.at !== null && props.items.length > 0)

watch(
  () => props.at,
  async (at) => {
    if (at === null) return
    position.value = { left: at.x, top: at.y }
    await nextTick()
    const element = menu.value
    if (element === null) return
    const rect = element.getBoundingClientRect()
    const margin = 8
    position.value = {
      left: Math.max(margin, Math.min(at.x, window.innerWidth - rect.width - margin)),
      top: Math.max(margin, Math.min(at.y, window.innerHeight - rect.height - margin)),
    }
    element.querySelector<HTMLButtonElement>('button')?.focus()
  },
)

function onOutside(event: Event): void {
  if (menu.value !== null && event.target instanceof Node && menu.value.contains(event.target)) return
  emit('close')
}

function onKey(event: KeyboardEvent): void {
  if (event.key === 'Escape') emit('close')
}

function close(): void {
  emit('close')
}

watch(open, (value) => {
  if (value) {
    // Menyuni ochgan bosishning o'zi uni yopib qo'ymasin.
    setTimeout(() => {
      document.addEventListener('pointerdown', onOutside, true)
      document.addEventListener('keydown', onKey)
      window.addEventListener('scroll', close, true)
      window.addEventListener('resize', close)
    })
  } else {
    detach()
  }
})

function detach(): void {
  document.removeEventListener('pointerdown', onOutside, true)
  document.removeEventListener('keydown', onKey)
  window.removeEventListener('scroll', close, true)
  window.removeEventListener('resize', close)
}

onBeforeUnmount(detach)

function choose(key: string): void {
  emit('select', key)
  emit('close')
}
</script>

<template>
  <Teleport to="body">
    <div
      v-if="open"
      ref="menu"
      class="fixed z-[70] min-w-48 overflow-hidden rounded-xl border border-line bg-ink-900 py-1 shadow-xl"
      :style="{ left: `${position.left}px`, top: `${position.top}px` }"
      role="menu"
    >
      <button
        v-for="item in props.items"
        :key="item.key"
        type="button"
        role="menuitem"
        class="flex w-full items-center gap-3 px-4 py-2.5 text-left text-sm hover:bg-ink-800 focus:bg-ink-800 focus:outline-none"
        :class="item.danger ? 'text-rose-400' : 'text-slate-100'"
        @click="choose(item.key)"
      >
        <AppIcon
          :name="item.icon"
          :size="16"
        />
        {{ item.label }}
      </button>
    </div>
  </Teleport>
</template>
