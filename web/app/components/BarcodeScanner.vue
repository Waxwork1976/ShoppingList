<script setup lang="ts">
// Camera barcode reader. Uses the browser's built-in BarcodeDetector when it has one (Chrome on Android),
// otherwise ZXing in JavaScript (Safari on iPhone), loaded only then. A code can also be typed.
const emit = defineEmits<{ detected: [code: string] }>()
const { t } = useI18n()

const video = ref<HTMLVideoElement | null>(null)
const status = ref<'starting' | 'scanning' | 'denied' | 'nocamera'>('starting')
const typed = ref('')

const FORMATS = ['ean_13', 'ean_8', 'upc_a', 'upc_e', 'code_128', 'qr_code']
let stream: MediaStream | null = null
let timer: ReturnType<typeof setInterval> | null = null
let zxingControls: { stop: () => void } | null = null
let done = false

/** QR codes on packaging usually hold a GS1 Digital Link (…/01/<GTIN>/…): keep the product number. */
function toCode(raw: string): string | null {
  const text = raw.trim()
  const gs1 = text.match(/\/01\/(\d{8,14})(?:[/?#]|$)/)
  if (gs1) return gs1[1]!
  return /^\d{6,14}$/.test(text) ? text : null
}

function found(raw: string) {
  const code = toCode(raw)
  if (!code || done) return
  done = true
  navigator.vibrate?.(60)
  stop()
  emit('detected', code)
}

interface NativeDetector { detect(source: HTMLVideoElement): Promise<{ rawValue: string }[]> }
type NativeDetectorCtor = (new (o: { formats: string[] }) => NativeDetector) & { getSupportedFormats(): Promise<string[]> }

async function start() {
  done = false
  status.value = 'starting'
  if (!navigator.mediaDevices?.getUserMedia) { status.value = 'nocamera'; return }
  try {
    const Native = (window as unknown as { BarcodeDetector?: NativeDetectorCtor }).BarcodeDetector
    const supported = Native ? await Native.getSupportedFormats().catch(() => [] as string[]) : []
    if (Native && supported.includes('ean_13')) {
      stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: { ideal: 'environment' } }, audio: false })
      video.value!.srcObject = stream
      await video.value!.play()
      const detector = new Native({ formats: FORMATS.filter(f => supported.includes(f)) })
      status.value = 'scanning'
      timer = setInterval(async () => {
        if (!video.value || video.value.readyState < 2) return
        try { const r = await detector.detect(video.value); if (r[0]) found(r[0].rawValue) }
        catch { /* next frame */ }
      }, 250)
    }
    else {
      const { BrowserMultiFormatReader } = await import('@zxing/browser')
      const reader = new BrowserMultiFormatReader()
      status.value = 'scanning'
      zxingControls = await reader.decodeFromConstraints(
        { video: { facingMode: { ideal: 'environment' } }, audio: false }, video.value!,
        result => { if (result) found(result.getText()) },
      )
    }
  }
  catch (e) {
    const name = (e as { name?: string })?.name
    status.value = name === 'NotAllowedError' || name === 'SecurityError' ? 'denied' : 'nocamera'
    stop()
  }
}

function stop() {
  if (timer) clearInterval(timer)
  timer = null
  zxingControls?.stop()
  zxingControls = null
  stream?.getTracks().forEach(tr => tr.stop())
  stream = null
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
    </div>
    <p class="muted small">{{ t('scan.help') }}</p>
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
.aim { position: absolute; left: 12%; right: 12%; top: 38%; bottom: 38%; border: 3px solid var(--color-accent); box-shadow: 0 0 0 999px rgba(0, 0, 0, .25); }
.overlay { position: absolute; inset: 0; display: grid; place-items: center; padding: 16px; text-align: center; color: #fff; font-weight: 600; }
.typed { display: flex; gap: 8px; }
.typed .input { flex: 1; min-width: 0; }
</style>
