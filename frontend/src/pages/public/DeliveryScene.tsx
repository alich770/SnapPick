import { useEffect, useRef, useState } from 'react'
import { prefersReducedMotion } from '../../components/motion'

// Animated hero illustration: a parcel travels drop-off point → sorting hub → pickup locker.
// One 10 s loop drives the SVG motion, the orange route trail, the status chips, and the parcel card,
// so every moving part tells the same story. Reduced motion shows a still frame at "Ready for pickup".

const CYCLE_MS = 10000
// Where along the route the parcel is at each moment (keyTimes ↔ keyPoints): wait, travel, pause at hub, travel, wait.
const KEY_TIMES = '0;0.12;0.45;0.55;0.86;1'
const KEY_POINTS = '0;0;0.5;0.5;1;1'
const ROUTE = 'M92 292 C 160 292, 170 132, 280 132 S 400 284, 468 284'

const STAGES = [
  { chip: 'Parcel collected', status: 'Dropped off at Achrafieh relay', icon: 'package-import', progress: 18 },
  { chip: 'In transit', status: 'On its way via Beirut sorting hub', icon: 'truck-delivery', progress: 58 },
  { chip: 'Ready for pickup', status: 'Waiting at Locker Verdun L2', icon: 'package', progress: 100 },
]

const stageAt = (t: number) => (t < 0.12 ? 0 : t < 0.86 ? 1 : 2)

const NODES = [
  { x: 92, y: 292, icon: 'building-store', label: 'Drop-off', chip: 0, chipPos: 'above' },
  { x: 280, y: 132, icon: 'building-warehouse', label: 'Sorting hub', chip: 1, chipPos: 'above' },
  { x: 468, y: 284, icon: 'lock-square', label: 'Pickup locker', chip: 2, chipPos: 'below' },
] as const

const pct = (v: number, of: number) => `${(v / of) * 100}%`

export default function DeliveryScene() {
  const svgRef = useRef<SVGSVGElement>(null)
  const reduced = prefersReducedMotion()
  const [stage, setStage] = useState(reduced ? 2 : 0)

  useEffect(() => {
    if (reduced) return
    const svg = svgRef.current
    // Start every SMIL animation at the same instant as the JS clock so chips and parcel stay in sync.
    const anims = svg ? Array.from(svg.querySelectorAll<SVGAnimationElement>('.sync')) : []
    const start = performance.now() + 900 // matches the scene's entrance delay
    const kick = window.setTimeout(() => anims.forEach((a) => a.beginElement()), 900)
    const timer = window.setInterval(() => {
      const elapsed = performance.now() - start
      if (elapsed < 0) return
      setStage(stageAt((elapsed % CYCLE_MS) / CYCLE_MS))
    }, 150)
    return () => { clearTimeout(kick); clearInterval(timer) }
  }, [reduced])

  const s = STAGES[stage]!

  return (
    <div className="scene" aria-label="Illustration: a parcel travelling from a drop-off point through the sorting hub to a pickup locker" role="img">
      <div className="scene-map">
        <svg ref={svgRef} viewBox="0 0 560 400" className="scene-svg" aria-hidden>
          <defs>
            <radialGradient id="scene-glow" cx="78%" cy="20%" r="70%">
              <stop offset="0%" stopColor="#FF6B35" stopOpacity=".14" />
              <stop offset="100%" stopColor="#FF6B35" stopOpacity="0" />
            </radialGradient>
            <filter id="parcel-shadow" x="-50%" y="-50%" width="200%" height="200%">
              <feDropShadow dx="0" dy="4" stdDeviation="4" floodColor="#14213D" floodOpacity=".25" />
            </filter>
          </defs>
          <rect width="560" height="400" fill="url(#scene-glow)" />
          {/* City blocks and streets */}
          <g fill="#eef1f6">
            <rect x="24" y="30" width="118" height="78" rx="14" />
            <rect x="160" y="30" width="74" height="56" rx="12" />
            <rect x="330" y="26" width="100" height="62" rx="12" />
            <rect x="446" y="26" width="92" height="120" rx="14" />
            <rect x="24" y="130" width="96" height="104" rx="14" />
            <rect x="138" y="196" width="104" height="58" rx="12" />
            <rect x="320" y="178" width="96" height="60" rx="12" />
            <rect x="24" y="336" width="150" height="44" rx="12" />
            <rect x="196" y="300" width="128" height="80" rx="14" />
            <rect x="350" y="338" width="188" height="42" rx="12" />
          </g>
          <g stroke="#e4e8ef" strokeWidth="2" fill="none">
            <path d="M0 120 H560" /><path d="M0 268 H560" /><path d="M150 0 V400" /><path d="M432 0 V400" />
          </g>

          {/* Route: grey base that draws itself in, then the orange trail that follows the parcel */}
          <path d={ROUTE} pathLength={1} className="route-base" />
          <path d={ROUTE} pathLength={1} className="route-dash" />
          <path d={ROUTE} pathLength={1} className="route-trail" strokeDasharray="1 1" strokeDashoffset={reduced ? 0 : 1}>
            {!reduced && (
              <animate className="sync" attributeName="stroke-dashoffset" begin="indefinite" dur={`${CYCLE_MS}ms`} repeatCount="indefinite"
                calcMode="linear" keyTimes={KEY_TIMES} values="1;1;0.5;0.5;0;0" />
            )}
          </path>

          {/* The parcel (the cube from the Snappick logo) */}
          <g filter="url(#parcel-shadow)" transform={reduced ? 'translate(468 284)' : undefined}>
            {!reduced && (
              <>
                <animateMotion className="sync" begin="indefinite" dur={`${CYCLE_MS}ms`} repeatCount="indefinite" calcMode="linear"
                  keyTimes={KEY_TIMES} keyPoints={KEY_POINTS} path={ROUTE} />
                <animate className="sync" attributeName="opacity" begin="indefinite" dur={`${CYCLE_MS}ms`} repeatCount="indefinite"
                  keyTimes="0;0.04;0.95;1" values="0;1;1;0" />
              </>
            )}
            <g transform="translate(-17 -34)">
              <rect x="0" y="0" width="34" height="34" rx="9" fill="#fff" stroke="#e7e9ee" />
              <g transform="translate(5 4) scale(0.088)" fill="#FF6B35">
                <path d="M137 2 L265 72 L137 144 L10 72 Z" />
                <path d="M-8 99 L122 171 L122 316 L-8 244 Z" />
                <path d="M152 171 L283 99 L283 244 L152 316 Z" />
              </g>
            </g>
          </g>
        </svg>

        {/* Markers and status chips are HTML on top of the SVG so they stay crisp and use the icon font */}
        {NODES.map((n, i) => {
          const active = stage === n.chip
          const reached = stage >= n.chip
          return (
            <div key={n.label} className="node-wrap" style={{ left: pct(n.x, 560), top: pct(n.y, 400) }}>
              <span className={`node ${reached ? 'reached' : ''} ${active ? 'active' : ''}`} style={{ animationDelay: `${0.7 + i * 0.25}s` }}>
                <i className={`ti ti-${n.icon}`} />
              </span>
              <span className={`node-chip ${n.chipPos} at-${i} ${active ? 'on' : ''}`}>
                <i className={`ti ti-${STAGES[n.chip]!.icon}`} /> {STAGES[n.chip]!.chip}
              </span>
            </div>
          )
        })}
      </div>

      <div className="scene-card">
        <div className="scene-card-head">
          <span className="sc-ic"><i className="ti ti-package" /></span>
          <div style={{ minWidth: 0 }}>
            <b className="mono">SP48213907</b>
            <small>Medium · 2.5 kg</small>
          </div>
          <span className="badge gray" title="This card is an animated example, not a real shipment">Demo</span>
        </div>
        <div className="sc-status" key={stage}>
          <span className={`sc-dot s${stage}`} />
          <div><b>{s.chip}</b><small>{s.status}</small></div>
        </div>
        <div className="sc-bar"><div style={{ width: `${s.progress}%` }} /></div>
        <div className="sc-steps">
          {['Dropped off', 'In transit', 'Ready'].map((l, i) => <span key={l} className={i <= stage ? 'on' : ''}>{l}</span>)}
        </div>
      </div>
    </div>
  )
}
