/**
 * ════════════════════════════════════════════════════════════════════════
 *  OVOZ USTIGA OVOZ — YAKUNIY FAYLNI YIG'ISH (2026-11-18)
 * ════════════════════════════════════════════════════════════════════════
 *
 * Kurator o'quvchi ovozini eshitib boradi, kerakli joyda to'xtatib izoh
 * yozadi va davom ettiradi. Natija — BITTA ovoz fayli:
 *
 *   o'quvchi[0 → t1] · izoh1 · o'quvchi[t1 → t2] · izoh2 · … · o'quvchi[tn → oxir]
 *
 * ★ BRAUZERDA, SERVERSIZ: ffmpeg kerak emas, server faylni oddiy ovozli
 *   xabar sifatida qabul qiladi (WAV `RIFF` sarlavhasi bilan taniladi).
 * ★ WAV 16 kHz MONO: nutq uchun yetarli, har brauzer (iOS ham) ijro etadi.
 *   Hajm ~32 KB/s, ya'ni 4 daqiqalik izoh ~7.5 MB — chat chegarasi ichida.
 * ★ 2026-12-14 — SIQILGAN FORMAT (Opus/WebM). WAV ~32 KB/s edi va 10 MB
 *   chegarasi jami 4:30 ga yetardi: o'quvchi 3 daqiqa o'qisa kuratorga 1:30
 *   qolardi (kurator Kamola). Endi brauzer `AudioEncoder` (WebCodecs) bilan
 *   Opus 32 kbit/s ga siqadi (~4 KB/s) — 10 daqiqa ~2.4 MB. Brauzer
 *   qo'llamasa (eski iOS) — avvalgidek WAV va eski 4:30 chegara
 *   (`maxReviewSeconds`).
 * ★ IZOH ATROFIDA QISQA PAUZA: o'quvchi ovozidan kurator ovoziga sakrash
 *   keskin eshitilmasin, izoh boshlangani sezilsin.
 */

export interface ReviewComment {
  /** O'quvchi ovozining qaysi soniyasida to'xtatilgan. */
  at: number
  blob: Blob
  durationSeconds: number
}

export interface RenderedReview {
  file: File
  durationSeconds: number
}

const SAMPLE_RATE = 16_000
const GAP_SECONDS = 0.35
const OPUS_BITRATE = 32_000

/** WAV: 10 MB chat/vazifa chegarasi ichida (~32 KB/s). */
export const MAX_WAV_SECONDS = 270
/** Opus: hajm muammo emas (~2.4 MB); chegara — telefon xotirasi (dekodlangan PCM). */
export const MAX_OPUS_SECONDS = 600

const OPUS_CONFIG = {
  codec: 'opus',
  sampleRate: SAMPLE_RATE,
  numberOfChannels: 1,
  bitrate: OPUS_BITRATE,
} as const

/*
  WebCodecs audio turlari TypeScript 5.6 `lib.dom` da yo'q — bizga kerakli
  qismi qo'lda (brauzerda bor-yo'qligi ish vaqtida tekshiriladi).
*/
interface EncodedChunk { byteLength: number, timestamp: number, copyTo: (target: Uint8Array) => void }
interface ChunkMetadata { decoderConfig?: { description?: ArrayBuffer | ArrayBufferView } }
interface AudioEncoderLike {
  configure: (config: { codec: string, sampleRate: number, numberOfChannels: number, bitrate: number }) => void
  encode: (frame: AudioFrameLike) => void
  flush: () => Promise<void>
  close: () => void
}
interface AudioFrameLike { close: () => void }
interface WebCodecs {
  AudioEncoder?: {
    new (init: { output: (chunk: EncodedChunk, metadata?: ChunkMetadata) => void, error: (error: unknown) => void }): AudioEncoderLike
    isConfigSupported: (config: typeof OPUS_CONFIG) => Promise<{ supported?: boolean }>
  }
  AudioData?: new (init: {
    format: 'f32-planar'
    sampleRate: number
    numberOfFrames: number
    numberOfChannels: number
    timestamp: number
    data: Float32Array
  }) => AudioFrameLike
}
const codecs = globalThis as unknown as WebCodecs

let opusSupport: Promise<boolean> | null = null

/** Brauzer Opus'ga siqa oladimi (natija keshlanadi). */
export function canEncodeOpus(): Promise<boolean> {
  opusSupport ??= (async () => {
    try {
      if (codecs.AudioEncoder === undefined || codecs.AudioData === undefined) return false
      const result = await codecs.AudioEncoder.isConfigSupported(OPUS_CONFIG)
      return result.supported === true
    } catch {
      return false
    }
  })()
  return opusSupport
}

/** Shu brauzerda yakuniy fayl qancha bo'lishi mumkin (soniya). */
export async function maxReviewSeconds(): Promise<number> {
  return (await canEncodeOpus()) ? MAX_OPUS_SECONDS : MAX_WAV_SECONDS
}

/** Har qanday ovoz konteynerini (webm/ogg/m4a/wav) PCM'ga. */
async function decode(blob: Blob): Promise<AudioBuffer> {
  const bytes = await blob.arrayBuffer()
  // Dekodlash uchun vaqtinchalik kontekst; `OfflineAudioContext` ning o'zi ham yetadi.
  const context = new OfflineAudioContext(1, 1, SAMPLE_RATE)
  return context.decodeAudioData(bytes)
}

export async function renderVoiceReview(
  source: Blob,
  comments: readonly ReviewComment[],
): Promise<RenderedReview> {
  const student = await decode(source)
  const sorted = [...comments].sort((a, b) => a.at - b.at)
  const decoded = await Promise.all(sorted.map((c) => decode(c.blob)))

  // Ijro rejasi: [manba, boshlanish, davomiylik] bo'laklari ketma-ket.
  interface Piece { buffer: AudioBuffer, offset: number, duration: number, gapAfter: number }
  const pieces: Piece[] = []
  let cursor = 0

  sorted.forEach((comment, index) => {
    const at = Math.min(Math.max(comment.at, cursor), student.duration)
    if (at > cursor) pieces.push({ buffer: student, offset: cursor, duration: at - cursor, gapAfter: GAP_SECONDS })
    const voice = decoded[index]!
    pieces.push({ buffer: voice, offset: 0, duration: voice.duration, gapAfter: GAP_SECONDS })
    cursor = at
  })
  if (student.duration > cursor) {
    pieces.push({ buffer: student, offset: cursor, duration: student.duration - cursor, gapAfter: 0 })
  }

  const total = pieces.reduce((sum, p) => sum + p.duration + p.gapAfter, 0)
  const context = new OfflineAudioContext(1, Math.max(1, Math.ceil(total * SAMPLE_RATE)), SAMPLE_RATE)

  let when = 0
  for (const piece of pieces) {
    const node = context.createBufferSource()
    node.buffer = piece.buffer
    node.connect(context.destination)
    node.start(when, piece.offset, piece.duration)
    when += piece.duration + piece.gapAfter
  }

  const mixed = await context.startRendering()
  const samples = mixed.getChannelData(0)
  const stamp = new Date().toISOString().slice(0, 16).replace(/[-:T]/g, '')

  const webm = (await canEncodeOpus()) ? await encodeOpusWebm(samples, SAMPLE_RATE).catch(() => null) : null
  const file = webm !== null
    ? new File([webm], `izoh-${stamp}.webm`, { type: 'audio/webm' })
    : new File([encodeWav(samples, SAMPLE_RATE)], `izoh-${stamp}.wav`, { type: 'audio/wav' })
  return { file, durationSeconds: Math.round(total) }
}

// ═══════════════════════════════════════════════════════════════ Opus → WebM

interface OpusPacket { data: Uint8Array, timestampUs: number }

/** PCM'ni Opus'ga siqadi va audio-faqat WebM faylga joylaydi. */
export async function encodeOpusWebm(samples: Float32Array, sampleRate: number): Promise<Blob> {
  const Encoder = codecs.AudioEncoder
  const Frame = codecs.AudioData
  if (Encoder === undefined || Frame === undefined) throw new Error('WebCodecs yo‘q')

  const packets: OpusPacket[] = []
  let description: Uint8Array | null = null
  let failure: unknown = null

  const encoder = new Encoder({
    output: (chunk, metadata) => {
      const data = new Uint8Array(chunk.byteLength)
      chunk.copyTo(data)
      packets.push({ data, timestampUs: chunk.timestamp })
      const desc = metadata?.decoderConfig?.description
      if (description === null && desc !== undefined) {
        description = desc instanceof ArrayBuffer
          ? new Uint8Array(desc.slice(0))
          : new Uint8Array(desc.buffer.slice(desc.byteOffset, desc.byteOffset + desc.byteLength) as ArrayBuffer)
      }
    },
    error: (error) => { failure = error },
  })
  encoder.configure({ ...OPUS_CONFIG, sampleRate })

  // 1 soniyalik bo'laklar: xotira kam, encoder navbati to'lib ketmaydi.
  const step = sampleRate
  for (let start = 0; start < samples.length; start += step) {
    const slice = samples.slice(start, Math.min(samples.length, start + step))
    const frame = new Frame({
      format: 'f32-planar',
      sampleRate,
      numberOfFrames: slice.length,
      numberOfChannels: 1,
      timestamp: Math.round((start / sampleRate) * 1_000_000),
      data: slice,
    })
    encoder.encode(frame)
    frame.close()
  }
  await encoder.flush()
  encoder.close()
  if (failure !== null) throw failure
  if (packets.length === 0) throw new Error('Opus: bo‘sh natija')

  const head = description ?? opusHead(sampleRate)
  return muxWebm(packets, head, (samples.length / sampleRate) * 1000)
}

/** RFC 7845 `OpusHead` — encoder `description` bermasa. */
function opusHead(inputSampleRate: number): Uint8Array {
  const head = new Uint8Array(19)
  const view = new DataView(head.buffer)
  head.set([0x4f, 0x70, 0x75, 0x73, 0x48, 0x65, 0x61, 0x64]) // "OpusHead"
  head[8] = 1 // versiya
  head[9] = 1 // mono
  view.setUint16(10, 312, true) // pre-skip (libopus, 48 kHz namunada)
  view.setUint32(12, inputSampleRate, true)
  view.setInt16(16, 0, true) // gain
  head[18] = 0 // mapping family
  return head
}

// --- EBML yordamchilari (Matroska/WebM, faqat bizga kerakli qismi) ---

type Bytes = Uint8Array

function concat(parts: readonly Bytes[]): Bytes {
  const out = new Uint8Array(parts.reduce((sum, p) => sum + p.length, 0))
  let offset = 0
  for (const part of parts) {
    out.set(part, offset)
    offset += part.length
  }
  return out
}

function idBytes(id: number): Bytes {
  const bytes: number[] = []
  for (let v = id; v > 0; v = Math.floor(v / 256)) bytes.unshift(v & 0xff)
  return new Uint8Array(bytes)
}

/** EBML o'lcham (VINT), 8 baytgacha. */
function sizeBytes(size: number): Bytes {
  for (let length = 1; length <= 8; length++) {
    if (size < 2 ** (7 * length) - 1) {
      const out = new Uint8Array(length)
      let v = size
      for (let i = length - 1; i >= 0; i--) {
        out[i] = v & 0xff
        v = Math.floor(v / 256)
      }
      out[0]! |= 1 << (8 - length)
      return out
    }
  }
  throw new Error('EBML: element juda katta')
}

function element(id: number, ...children: Bytes[]): Bytes {
  const body = concat(children)
  return concat([idBytes(id), sizeBytes(body.length), body])
}

function uint(id: number, value: number): Bytes {
  const bytes: number[] = []
  let v = Math.max(0, Math.floor(value))
  do {
    bytes.unshift(v & 0xff)
    v = Math.floor(v / 256)
  } while (v > 0)
  return element(id, new Uint8Array(bytes))
}

function float(id: number, value: number): Bytes {
  const data = new Uint8Array(8)
  new DataView(data.buffer).setFloat64(0, value)
  return element(id, data)
}

function text(id: number, value: string): Bytes {
  return element(id, new TextEncoder().encode(value))
}

/** Har ~5 soniyada yangi Cluster (SimpleBlock vaqti int16 ms). */
const CLUSTER_MS = 5_000

function muxWebm(packets: readonly OpusPacket[], head: Bytes, durationMs: number): Blob {
  const preSkip = head.length >= 12 ? new DataView(head.buffer, head.byteOffset).getUint16(10, true) : 312

  const header = element(0x1a45dfa3,
    uint(0x4286, 1), uint(0x42f7, 1), uint(0x42f2, 4), uint(0x42f3, 8),
    text(0x4282, 'webm'), uint(0x4287, 4), uint(0x4285, 2))

  const info = element(0x1549a966,
    uint(0x2ad7b1, 1_000_000),
    text(0x4d80, 'zinnur'), text(0x5741, 'zinnur'),
    float(0x4489, durationMs))

  const tracks = element(0x1654ae6b, element(0xae,
    uint(0xd7, 1), uint(0x73c5, 1), uint(0x83, 2),
    text(0x86, 'A_OPUS'),
    element(0x63a2, head),
    uint(0x56aa, Math.round((preSkip / 48_000) * 1e9)),
    uint(0x56bb, 80_000_000),
    element(0xe1, float(0xb5, 48_000), uint(0x9f, 1))))

  // Clusterlar va ularning Segment ichidagi o'rni (Cues uchun).
  const clusters: Bytes[] = []
  const cuePoints: { timeMs: number, position: number }[] = []
  let position = info.length + tracks.length
  let index = 0
  while (index < packets.length) {
    const startMs = Math.round(packets[index]!.timestampUs / 1000)
    const blocks: Bytes[] = [uint(0xe7, startMs)]
    while (index < packets.length) {
      const packet = packets[index]!
      const relative = Math.round(packet.timestampUs / 1000) - startMs
      if (relative >= CLUSTER_MS && blocks.length > 1) break
      const block = new Uint8Array(4 + packet.data.length)
      block[0] = 0x81 // track 1
      new DataView(block.buffer).setInt16(1, relative)
      block[3] = 0x80 // keyframe
      block.set(packet.data, 4)
      blocks.push(element(0xa3, block))
      index++
    }
    const cluster = element(0x1f43b675, ...blocks)
    cuePoints.push({ timeMs: startMs, position })
    position += cluster.length
    clusters.push(cluster)
  }

  const cues = element(0x1c53bb6b, ...cuePoints.map((cue) => element(0xbb,
    uint(0xb3, cue.timeMs),
    element(0xb7, uint(0xf7, 1), uint(0xf1, cue.position)))))

  const segment = element(0x18538067, info, tracks, ...clusters, cues)
  return new Blob([header, segment], { type: 'audio/webm' })
}

/** 16-bit PCM WAV (RIFF) — eng oddiy, hamma joyda ijro etiladigan format. */
function encodeWav(samples: Float32Array, sampleRate: number): Blob {
  const buffer = new ArrayBuffer(44 + samples.length * 2)
  const view = new DataView(buffer)
  const text = (offset: number, value: string): void => {
    for (let i = 0; i < value.length; i++) view.setUint8(offset + i, value.charCodeAt(i))
  }

  text(0, 'RIFF')
  view.setUint32(4, 36 + samples.length * 2, true)
  text(8, 'WAVE')
  text(12, 'fmt ')
  view.setUint32(16, 16, true)
  view.setUint16(20, 1, true) // PCM
  view.setUint16(22, 1, true) // mono
  view.setUint32(24, sampleRate, true)
  view.setUint32(28, sampleRate * 2, true)
  view.setUint16(32, 2, true)
  view.setUint16(34, 16, true)
  text(36, 'data')
  view.setUint32(40, samples.length * 2, true)

  let offset = 44
  for (const sample of samples) {
    const clamped = Math.max(-1, Math.min(1, sample))
    view.setInt16(offset, clamped < 0 ? clamped * 0x8000 : clamped * 0x7fff, true)
    offset += 2
  }
  return new Blob([buffer], { type: 'audio/wav' })
}
