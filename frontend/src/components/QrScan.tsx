import { useEffect, useRef, useState } from 'react'
import QrScanner from 'qr-scanner'

// Camera QR scanning for the counter. The label QR encodes a tracking link; the API accepts it as-is.

/** Live camera view that calls onScan once with the first QR code it reads. */
export function CameraScanner({ onScan, onClose }: { onScan: (text: string) => void; onClose: () => void }) {
  const video = useRef<HTMLVideoElement>(null)
  const [error, setError] = useState<string | null>(null)
  const [cameras, setCameras] = useState<QrScanner.Camera[]>([])
  const scanner = useRef<QrScanner | null>(null)
  const done = useRef(false)
  const handler = useRef(onScan)
  handler.current = onScan

  useEffect(() => {
    if (!video.current) return
    const s = new QrScanner(video.current, (result) => {
      if (done.current) return
      done.current = true
      navigator.vibrate?.(60)
      handler.current(result.data)
    }, { preferredCamera: 'environment', highlightScanRegion: true, highlightCodeOutline: true, returnDetailedScanResult: true })
    scanner.current = s
    s.start()
      .then(() => QrScanner.listCameras(true).then(setCameras).catch(() => {}))
      .catch((e: unknown) => {
        const msg = String((e as Error)?.message ?? e)
        setError(/permission|denied|notallowed/i.test(msg)
          ? 'Camera access was blocked. Allow the camera for this site in your browser, or type the code instead.'
          : 'No camera was found. Type the tracking number instead.')
      })
    return () => { s.stop(); s.destroy(); scanner.current = null }
  }, [])

  useEffect(() => {
    const onKey = (e: KeyboardEvent) => e.key === 'Escape' && onClose()
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [onClose])

  return (
    <div className="overlay" onClick={onClose}>
      <div className="dialog scan-modal" role="dialog" aria-modal="true" aria-labelledby="scan-title" onClick={(e) => e.stopPropagation()}>
        <div className="scan-head">
          <h2 id="scan-title">Scan the label</h2>
          <button className="btn btn-ghost btn-icon" onClick={onClose} aria-label="Close"><i className="ti ti-x" /></button>
        </div>
        <div className="scan-video">
          <video ref={video} muted playsInline />
          {error && <div className="scan-error"><i className="ti ti-camera-off" /><span>{error}</span></div>}
        </div>
        <div className="scan-foot">
          <span className="help">Hold the QR code on the parcel label inside the frame.</span>
          {cameras.length > 1 && (
            <select className="input" style={{ height: 34, width: 'auto' }} aria-label="Camera"
              onChange={(e) => scanner.current?.setCamera(e.target.value)}>
              {cameras.map((c) => <option key={c.id} value={c.id}>{c.label || 'Camera'}</option>)}
            </select>
          )}
        </div>
      </div>
    </div>
  )
}

/** Text input for a tracking number / scanned code, with a button that opens the camera. */
export function ScanInput({ value, onChange, onScanned, autoFocus, id = 'code' }: {
  value: string
  onChange: (v: string) => void
  onScanned?: (v: string) => void
  autoFocus?: boolean
  id?: string
}) {
  const [camera, setCamera] = useState(false)
  return (
    <>
      <div className="scan-input">
        <i className="ti ti-qrcode" />
        <input id={id} className="input" value={value} onChange={(e) => onChange(e.target.value)} placeholder="Scan or type the tracking number (SP…)"
          autoComplete="off" autoFocus={autoFocus} spellCheck={false} />
        <button type="button" className="btn btn-dark btn-sm" onClick={() => setCamera(true)}>
          <i className="ti ti-camera" /> <span className="hide-sm">Use camera</span>
        </button>
      </div>
      {camera && (
        <CameraScanner onClose={() => setCamera(false)} onScan={(text) => {
          setCamera(false)
          onChange(text)
          onScanned?.(text)
        }} />
      )}
    </>
  )
}
