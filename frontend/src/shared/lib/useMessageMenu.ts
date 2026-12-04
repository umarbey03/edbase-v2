import { ref, shallowRef } from 'vue'

/**
 * Xabar menyusini ochish: o'ng tugma / Android uzoq bosishi (`contextmenu`)
 * va iOS uchun qo'lda uzoq bosish (Safari `contextmenu` bermaydi).
 * `ContextMenu.vue` bilan birga ishlatiladi (2026-12-04).
 */
const LONG_PRESS_MS = 500
const MOVE_TOLERANCE_PX = 10

export function useMessageMenu<T>() {
  const at = ref<{ x: number, y: number } | null>(null)
  const target = shallowRef<T | null>(null)

  let timer: ReturnType<typeof setTimeout> | null = null
  let startX = 0
  let startY = 0

  function openAt(x: number, y: number, item: T): void {
    target.value = item
    at.value = { x, y }
    navigator.vibrate?.(15)
  }

  function cancelPress(): void {
    if (timer !== null) clearTimeout(timer)
    timer = null
  }

  function onContextMenu(event: MouseEvent, item: T): void {
    event.preventDefault()
    cancelPress()
    if (at.value !== null && target.value === item) return
    openAt(event.clientX, event.clientY, item)
  }

  function onPointerDown(event: PointerEvent, item: T): void {
    if (event.pointerType !== 'touch') return
    cancelPress()
    startX = event.clientX
    startY = event.clientY
    timer = setTimeout(() => {
      timer = null
      if (at.value === null) openAt(startX, startY, item)
    }, LONG_PRESS_MS)
  }

  function onPointerMove(event: PointerEvent): void {
    if (timer === null) return
    if (Math.hypot(event.clientX - startX, event.clientY - startY) > MOVE_TOLERANCE_PX) cancelPress()
  }

  function close(): void {
    cancelPress()
    at.value = null
    target.value = null
  }

  return {
    at,
    target,
    close,
    /** Pufakchaga ulanadigan hodisalar. */
    bind: (item: T) => ({
      onContextmenu: (event: MouseEvent) => onContextMenu(event, item),
      onPointerdown: (event: PointerEvent) => onPointerDown(event, item),
      onPointermove: onPointerMove,
      onPointerup: cancelPress,
      onPointercancel: cancelPress,
    }),
  }
}
