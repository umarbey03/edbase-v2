import { defineComponent, h } from 'vue'

import { splitStamps } from '../model/timestamps'

/**
 * Tahlil matni: `[12:34]` belgilari tugmaga aylanadi. Video yonida ochilgan
 * bo'lsa (`seekable`) bosilganda o'sha joyga o'tadi; videosiz (ustozning
 * "Darslarim" ro'yxati) — shunchaki ajralib turadigan belgi.
 *
 * ★ RENDER FUNKSIYA, SHABLON EMAS: matn `whitespace-pre-line` bilan
 *   chiziladi, shablonni formatlash esa segmentlar orasiga ortiqcha bo'shliq
 *   qo'shib yuborardi. `v-html` YO'Q — segmentlar oddiy matn tugunlari.
 */
export default defineComponent({
  name: 'StampText',
  props: {
    text: { type: String, required: true },
    seekable: { type: Boolean, default: false },
  },
  emits: { seek: (seconds: number) => Number.isFinite(seconds) },
  setup(props, { emit }) {
    return () =>
      h(
        'p',
        { class: 'whitespace-pre-line text-sm leading-relaxed text-slate-200' },
        splitStamps(props.text).map((seg) => {
          if (seg.seconds === null) return seg.text
          const seconds = seg.seconds
          return props.seekable
            ? h(
                'button',
                {
                  type: 'button',
                  class:
                    'mx-0.5 rounded bg-brand-500/15 px-1 font-mono text-xs font-semibold text-brand-300 hover:bg-brand-500/25',
                  title: `Videoni ${seg.text} ga o‘tkazish`,
                  onClick: () => emit('seek', seconds),
                },
                seg.text,
              )
            : h(
                'span',
                { class: 'mx-0.5 rounded bg-ink-800 px-1 font-mono text-xs font-semibold text-slate-300' },
                seg.text,
              )
        }),
      )
  },
})

