import { onBeforeUnmount, ref, watch } from 'vue'
import type { Ref } from 'vue'

/**
 * Element ekranga (yoki unga `margin` qadar) yaqinlashganda `true` bo'ladi va
 * shunday QOLADI (2026-12-07). Chat fayllari faqat ko'ringanda yuklansin —
 * uzun yozishmada eski xabarlar fayllari aylantirilgandagina so'raladi.
 *
 * `IntersectionObserver` yo'q eski brauzerda darhol `true`.
 */
export function useInViewOnce(target: Ref<HTMLElement | null>, margin = '400px'): Ref<boolean> {
  const seen = ref(typeof IntersectionObserver === 'undefined')
  let observer: IntersectionObserver | null = null

  function stop(): void {
    observer?.disconnect()
    observer = null
  }

  watch(
    target,
    (element) => {
      stop()
      if (seen.value || element === null) return
      observer = new IntersectionObserver(
        (entries) => {
          if (entries.some((entry) => entry.isIntersecting)) {
            seen.value = true
            stop()
          }
        },
        { rootMargin: margin },
      )
      observer.observe(element)
    },
    { immediate: true, flush: 'post' },
  )

  onBeforeUnmount(stop)
  return seen
}
