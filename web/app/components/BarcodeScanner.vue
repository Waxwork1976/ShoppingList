<script setup lang="ts">
// Camera barcode reader. Uses the browser's built-in BarcodeDetector when it has one (Chrome on Android),
// otherwise ZXing in JavaScript (Safari on iPhone), loaded only then.
// Small or curved codes (cans, yoghurts) need a sharp picture: we ask for full HD with continuous autofocus
// and a slight zoom, offer the flash, and can read a full-resolution photo taken with the camera app.
// A code can also be typed.
const emit = defineEmits<{ detected: [code: string] }>()
const { t } = useI18n()

const video = ref<HTMLVideoElement | null>(null)
const photoInput = ref<HTMLInputElement | null>(null)
const status = ref<'starting' | 'scanning' | 'denied' | 'nocamera'>('starting')
const typed = ref('')
const slow = ref(false) // nothing read after a few seconds: show tips
const torchAvailable = ref(false)
const torchOn = ref(false)
const photoMessage = ref<string | null>(null)
const readingPhoto = ref(false)

const FORMATS = ['ean_13', 'ean_8', 'upc_a', 'upc_e', 'code_128', 'qr_code']
const SLOW_MS = 6000
let stream: MediaStream | null = null
let timer: ReturnType<typeof setInterval> | null = null
let slowTimer: ReturnType<typeof setTimeout> | null = null
let zxingControls: { stop: () => void } | null = null
let detector: NativeDetector | null = null
let done = false

/** QR codes on packaging usually hold a GS1 Digital Link (…/01/<GTIN>/…): keep the product number. */
function toCode(raw: string): string | null {
  const text = raw.trim()
  const gs1 = text.match(/\/01\/(\d{8,14})(?:[/?#]|$)/)
  if (gs1) return gs1[1]!
  return /^\d{6,14}$/.test(text) ? text : null
}

function found(raw: string): boolean {
  const code = toCode(raw)
  if (!code || done) return false
  done = true
  navigator.vibrate?.(60)
  stop()
  emit('detected', code)
  return true
}

interface NativeDetector { detect(source: ImageBitmapSource): Promise<{ rawValue: string }[]> }
type NativeDetectorCtor = (new (o: { formats: string[] }) => NativeDetector) & { getSupportedFormats(): Promise<string[]> }

async function nativeDetector(): Promise<NativeDetector | null> {
  if (detector) return detector
  const Native = (window as unknown as { BarcodeDetector?: NativeDetectorCtor }).BarcodeDetector
  if (!Native) return null
  const supported = await Native.getSupportedFormats().catch(() => [] as string[])
  if (!supported.includes('ean_13')) return null
  detector = new Native({ formats: FORMATS.filter(f => supported.includes(f)) })
  return detector
}

/** Sharper picture where the phone allows it: continuous autofocus and a slight zoom (hold the phone further, it focuses). */
async function tuneCamera(track: MediaStreamTrack) {
  type Caps = MediaTrackCapabilities & { focusMode?: string[]; zoom?: { min: number; max: number }; torch?: boolean }
  const caps = (track.getCapabilities?.() ?? {}) as Caps
  torchAvailable.value = !!caps.torch
  const advanced: Record<string, unknown>[] = []
  if (caps.focusMode?.includes('continuous')) advanced.push({ focusMode: 'continuous' })
  if (caps.zoom && caps.zoom.max >= 1.5) advanced.push({ zoom: Math.min(2, caps.zoom.max) })
  if (advanced.length) {
    try { await track.applyConstraints({ advanced } as MediaTrackConstraints) }
    catch { /* keep the defaults */ }
  }
}

async function toggleTorch() {
  const track = stream?.getVideoTracks()[0]
  if (!track) return
  try {
    await track.applyConstraints({ advanced: [{ torch: !torchOn.value }] } as unknown as MediaTrackConstraints)
    torchOn.value = !torchOn.value
  }
  catch { torchAvailable.value = false }
}

async function start() {
  done = false
  slow.value = false
  photoMessage.value = null
  status.value = 'starting'
  if (!navigator.mediaDevices?.getUserMedia) { status.value = 'nocamera'; return }
  try {
    stream = await navigator.mediaDevices.getUserMedia({
      video: { facingMode: { ideal: 'environment' }, width: { ideal: 1920 }, height: { ideal: 1080 } },
      audio: false,
    })
    const track = stream.getVideoTracks()[0]
    if (track) await tuneCamera(track)
    const native = await nativeDetector()
    if (native) {
      video.value!.srcObject = stream
      await video.value!.play()
      timer = setInterval(async () => {
        if (!video.value || video.value.readyState < 2) return
        try { for (const r of await native.detect(video.value)) if (found(r.rawValue)) return }
        catch { /* next frame */ }
      }, 200)
    }
    else {
      const { BrowserMultiFormatReader } = await import('@zxing/browser')
      zxingControls = await new BrowserMultiFormatReader().decodeFromStream(stream, video.value!,
        result => { if (result) found(result.getText()) })
    }
    status.value = 'scanning'
    slowTimer = setTimeout(() => { if (!done) slow.value = true }, SLOW_MS)
  }
  catch (e) {
    const name = (e as { name?: string })?.name
    status.value = name === 'NotAllowedError' || name === 'SecurityError' ? 'denied' : 'nocamera'
    stop()
  }
}

function stop() {
  if (timer) clearInterval(timer)
  if (slowTimer) clearTimeout(slowTimer)
  timer = slowTimer = null
  zxingControls?.stop()
  zxingControls = null
  stream?.getTracks().forEach(tr => tr.stop())
  stream = null
  torchOn.value = false
}

/** "Prendre une photo": the camera app takes a full-resolution, focused picture; we look for a code in it. */
async function onPhoto(e: Event) {
  const input = e.target as HTMLInputElement
  const file = input.files?.[0]
  input.value = ''
  if (!file) return
  readingPhoto.value = true
  photoMessage.value = null
  try {
    const native = await nativeDetector()
    if (native) {
      const bitmap = await createImageBitmap(file)
      try { for (const r of await native.detect(bitmap)) if (found(r.rawValue)) return }
      finally { bitmap.close() }
    }
    else {
      const { BrowserMultiFormatReader } = await import('@zxing/browser')
      const url = URL.createObjectURL(file)
      try { if (found((await new BrowserMultiFormatReader().decodeFromImageUrl(url)).getText())) return }
      catch { /* no code found */ }
      finally { URL.revokeObjectURL(url) }
    }
    photoMessage.value = t('scan.photoNoCode')
  }
  catch { photoMessage.value = t('scan.photoNoCode') }
  finally { readingPhoto.value = false }
}

function submitTyped() {
  const code = toCode(typed.value)
  if (code) { stop(); emit('detected', code) }
}

onMounted(start)
onBeforeUnmount(stop)
defineExpose({ restart: start })
</script>

<template>
  <div class="scanner">
    <div class="viewport">
      <video ref="video" muted playsinline autoplay />
      <div v-if="status === 'scanning'" class="aim" aria-hidden="true" />
      <div v-if="status !== 'scanning'" class="overlay">
        <span v-if="status === 'starting'">{{ t('scan.starting') }}</span>
        <span v-else-if="status === 'denied'">{{ t('scan.denied') }}</span>
        <span v-else>{{ t('scan.noCamera') }}</span>
      </div>
      <button v-if="torchAvailable && status === 'scanning'" type="button" class="torch" :aria-pressed="torchOn" @click="toggleTorch">
        {{ torchOn ? t('scan.torchOff') : t('scan.torchOn') }}
      </button>
    </div>

    <p v-if="slow" class="tips small" role="status">{{ t('scan.tips') }}</p>
    <p v-else class="muted small">{{ t('scan.help') }}</p>

    <button type="button" class="btn btn-block" :disabled="readingPhoto" @click="photoInput?.click()">
      {{ readingPhoto ? t('scan.readingPhoto') : t('scan.takePhoto') }}
    </button>
    <input ref="photoInput" type="file" accept="image/*" capture="environment" hidden @change="onPhoto">
    <p v-if="photoMessage" class="tips small" role="alert">{{ photoMessage }}</p>

    <form class="typed" @submit.prevent="submitTyped">
      <input v-model="typed" class="input" inputmode="numeric" pattern="[0-9]{6,14}" :placeholder="t('scan.typeCode')" :aria-label="t('scan.typeCode')">
      <button class="btn" :disabled="!toCode(typed)">OK</button>
    </form>
  </div>
</template>

<style scoped>
.scanner { display: flex; flex-direction: column; gap: 10px; }
.viewport { position: relative; aspect-ratio: 4 / 3; background: #000; overflow: hidden; border: 2px solid var(--color-text); }
video { width: 100%; height: 100%; object-fit: cover; display: block; }
.aim { position: absolute; left: 10%; right: 10%; top: 32%; bottom: 32%; border: 3px solid var(--color-accent); box-shadow: 0 0 0 999px rgba(0, 0, 0, .25); pointer-events: none; }
.overlay { position: absolute; inset: 0; display: grid; place-items: center; padding: 16px; text-align: center; color: #fff; font-weight: 600; }
.torch { position: absolute; right: 8px; bottom: 8px; min-height: 36px; padding: 0 12px; border: 2px solid #fff; background: rgba(0, 0, 0, .55); color: #fff; font-weight: 700; cursor: pointer; }
.torch[aria-pressed='true'] { background: #fff; color: #000; }
.tips { margin: 0; padding: 8px 10px; border-left: 3px solid var(--color-accent); background: var(--color-neutral-100); }
.typed { display: flex; gap: 8px; }
.typed .input { flex: 1; min-width: 0; }
</style>
