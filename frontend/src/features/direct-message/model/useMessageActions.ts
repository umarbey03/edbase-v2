import { useQueryClient } from '@tanstack/vue-query'
import { computed } from 'vue'

import { deleteDirectMessage } from '@/entities/direct-message'
import { toUserMessage } from '@/shared/api'
import { useConfirm } from '@/shared/lib/useConfirm'
import { useMessageMenu } from '@/shared/lib/useMessageMenu'
import { showToast } from '@/shared/lib/useToast'
import type { DirectMessageAttachmentDto, DirectMessageDto } from '@/shared/types'
import type { ContextMenuItem } from '@/shared/ui'

/** Server bilan bir xil — `DirectMessageService.DeleteWindow`. */
const DELETE_WINDOW_MS = 24 * 60 * 60 * 1000

/**
 * ════════════════════════════════════════════════════════════════════════
 *  XABAR AMALLARI — uzoq bosish menyusi (2026-12-04)
 * ════════════════════════════════════════════════════════════════════════
 *
 * Yordamchi ustoz so'rovi: ovozli xabarni o'chirish va boshqa o'quvchilarga
 * ulashish. O'quvchi chati ham, yordamchi ustoz paneli ham shu bitta
 * mantiqdan foydalanadi:
 *   • Nusxa olish — matn bo'lsa;
 *   • Boshqa o'quvchilarga yuborish — ovoz bo'lsa va `onShare` berilsa (xodim);
 *   • O'chirish — o'z xabarim, 24 soat ichida.
 */
export function useMessageActions(options: {
  /** Ovozni ulashish (faqat xodim). Berilmasa — band chiqmaydi. */
  onShare?: (attachment: DirectMessageAttachmentDto) => void
  /** O'qish rejimi (zaxira kurator) — o'chirish yo'q. */
  readOnly?: () => boolean
  onDeleted?: () => void
}) {
  const menu = useMessageMenu<DirectMessageDto>()
  const confirm = useConfirm()
  const queryClient = useQueryClient()

  function voiceOf(message: DirectMessageDto): DirectMessageAttachmentDto | null {
    return (message.attachments ?? []).find((a) => a.kind === 'Audio') ?? null
  }

  function canDelete(message: DirectMessageDto): boolean {
    return message.mine
      && options.readOnly?.() !== true
      && Date.now() - new Date(message.sentAt).getTime() < DELETE_WINDOW_MS
  }

  const items = computed<ContextMenuItem[]>(() => {
    const message = menu.target.value
    if (message === null) return []
    const list: ContextMenuItem[] = []
    if (message.body.trim().length > 0) list.push({ key: 'copy', label: 'Nusxa olish', icon: 'clipboard' })
    if (options.onShare !== undefined && voiceOf(message) !== null) {
      list.push({ key: 'share', label: 'Boshqa o‘quvchilarga yuborish', icon: 'users' })
    }
    if (canDelete(message)) list.push({ key: 'delete', label: 'O‘chirish', icon: 'trash', danger: true })
    return list
  })

  async function remove(message: DirectMessageDto): Promise<void> {
    const ok = await confirm({
      title: 'Xabarni o‘chirish',
      message: 'Xabar ikkala tomonda ham o‘chadi. Buni qaytarib bo‘lmaydi.',
      confirmLabel: 'O‘chirish',
      tone: 'danger',
    })
    if (!ok) return
    try {
      await deleteDirectMessage(message.id)
      void queryClient.invalidateQueries({ queryKey: ['dm'] })
      options.onDeleted?.()
    } catch (error) {
      showToast(toUserMessage(error), 'error')
    }
  }

  function select(key: string): void {
    const message = menu.target.value
    if (message === null) return
    if (key === 'copy') {
      void navigator.clipboard?.writeText(message.body).then(
        () => showToast('Nusxa olindi'),
        () => showToast('Nusxa olib bo‘lmadi', 'error'),
      )
    } else if (key === 'share') {
      const voice = voiceOf(message)
      if (voice !== null) options.onShare?.(voice)
    } else if (key === 'delete') {
      void remove(message)
    }
  }

  return {
    menuAt: menu.at,
    menuItems: items,
    bindMessage: menu.bind,
    closeMenu: menu.close,
    selectMenu: select,
  }
}
