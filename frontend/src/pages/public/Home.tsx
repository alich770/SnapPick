import { useState, type CSSProperties, type FormEvent } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { api } from '../../api'
import { formatDate, money, ParcelProgress, StatusPill, statusIcon, statusLabel, useApi } from '../../components/common'
import { CountUp, Reveal, useInView } from '../../components/motion'
import { Spinner } from '../../components/ui'
import type { ParcelSize, PickupPoint, Tracking } from '../../types'
import DeliveryScene from './DeliveryScene'

// Layout follows the Figma file "Snappick — Landing page redesign" (frame "Landing page — Desktop 1440").

const delay = (ms: number) => ({ '--d': `${ms}ms` }) as CSSProperties

// Tracking-number form used on the tracking page. It navigates to /track/:code.
export function TrackForm({ initial = '', large = false }: { initial?: string; large?: boolean }) {
  const [code, setCode] = useState(initial)
  const [error, setError] = useState(false)
  const navigate = useNavigate()
  return (
    <form className="track-form" onSubmit={(e) => {
      e.preventDefault()
      if (!code.trim()) { setError(true); return }
      navigate(`/track/${encodeURIComponent(code.trim().toUpperCase())}`)
    }}>
      <div className="input-icon">
        <i className="ti ti-barcode" />
        <input className={`input ${large ? 'input-lg' : ''}`} placeholder="Tracking number, e.g. SP12345678" value={code}
          aria-label="Tracking number" aria-invalid={error} onChange={(e) => { setCode(e.target.value); setError(false) }} />
      </div>
      <button className={`btn btn-primary ${large ? 'btn-lg' : ''}`} type="submit"><i className="ti ti-radar" /> Track</button>
    </form>
  )
}

// ---------------------------------------------------------------------------
// Hero
// ---------------------------------------------------------------------------

function Hero({ points, services }: { points: PickupPoint[] | null; services: ParcelSize[] | null }) {
  const cities = new Set(points?.map((p) => p.city)).size
  const from = services?.length ? Math.min(...services.map((s) => s.basePrice)) : null
  const whole = (n: number) => String(Math.round(n))
  // Every number here comes from the API; nothing is invented.
  const stats: [string, number | null, (n: number) => string][] = [
    ['Pickup points', points ? points.length : null, whole],
    ['Cities covered', points ? cities : null, whole],
    ['Parcel sizes', services ? services.length : null, whole],
    ['Starting price', from, money],
  ]

  return (
    <section className="hero">
      <div className="hero-ambient" aria-hidden />
      <div className="wrap">
        <div className="hero-copy">
          <span className="eyebrow enter" style={delay(0)}><span className="tag"><span className="live-dot" />Live</span> Pickup points and lockers near you</span>
          <h1 className="enter" style={delay(80)}>Parcels, dropped off and picked up <em>on your schedule.</em></h1>
          <p className="lead enter" style={delay(180)}>
            Snappick sends your parcels through a network of partner shops and lockers. It’s cheaper than home delivery, tracked at every step, and nobody has to wait at home.
          </p>
          <div className="hero-ctas">
            <Link to="/send" className="btn btn-primary btn-lg enter" style={delay(280)}><i className="ti ti-send" /> Send a parcel</Link>
            <a href="#track" className="btn btn-lg enter" style={delay(340)}><i className="ti ti-radar" /> Track a parcel</a>
          </div>
          <dl className="hero-stats">
            {stats.map(([label, value, format], i) => (
              <div key={label} className="enter" style={delay(440 + i * 70)}>
                <dd>{value === null ? <span className="skel" style={{ display: 'inline-block', width: 48, height: 26 }} /> : <CountUp value={value} format={format} />}</dd>
                <dt>{label}</dt>
              </div>
            ))}
          </dl>
        </div>
        <div className="hero-visual"><DeliveryScene /></div>
      </div>
    </section>
  )
}

// ---------------------------------------------------------------------------
// How it works: three steps on one route
// ---------------------------------------------------------------------------

const STEPS = [
  ['send', 'Book online', 'Pick a parcel size, your drop-off point, and the pickup point nearest the recipient. Your QR label is ready instantly.', ['Choose a size', 'QR label']],
  ['building-store', 'Drop it off', 'Hand the parcel in at any partner shop or locker. The agent scans your QR code and it’s on its way.', ['Scan at the counter', 'Live tracking']],
  ['key', 'Collect with a PIN', 'The recipient is notified when it arrives and collects it with a one-time PIN: 14 days at shops, 7 at lockers.', ['Notification', '6-digit PIN']],
] as const

function HowItWorks() {
  const [ref, inView] = useInView<HTMLDivElement>(0.25)
  return (
    <section className="section how-section">
      <div className="wrap">
        <Reveal className="section-head center">
          <span className="kicker">How it works</span>
          <h2>Three steps from your hands to theirs</h2>
          <p>No courier windows and no missed deliveries. Parcels wait safely at a pickup point until they’re collected.</p>
        </Reveal>
        <div ref={ref} className={`journey ${inView ? 'in' : ''}`}>
          <div className="journey-line" aria-hidden><span /></div>
          {STEPS.map(([icon, title, text, tags], i) => (
            <article className="jstep" key={title} style={delay(250 + i * 220)}>
              <div className="jstep-marker"><span className={`jstep-icon ${i === 2 ? 'accent' : ''}`}><i className={`ti ti-${icon}`} /></span></div>
              <div className="jstep-card">
                <span className="jstep-num">Step {i + 1}</span>
                <h3>{title}</h3>
                <p>{text}</p>
                <div className="jstep-tags">{tags.map((t) => <span key={t}>{t}</span>)}</div>
              </div>
            </article>
          ))}
        </div>
      </div>
    </section>
  )
}

// ---------------------------------------------------------------------------
// Tracking: real lookups against the API, with a clearly labelled example before the first search
// ---------------------------------------------------------------------------

const EXAMPLE: Tracking = {
  trackingNumber: 'EXAMPLE', status: 'OutForDelivery', currentLocation: 'With driver, heading to Locker Verdun L2', journey: { stops: [], current: null }, pickupPoint: 'Locker Verdun L2', pickupAddress: 'Verdun street, Beirut', pickupDeadline: null,
  history: [
    { status: 'Created', locationNote: 'Shipment created online', at: '' },
    { status: 'DroppedOff', locationNote: 'Dropped off at Hamra shop #12', at: '' },
    { status: 'AtSortingHub', locationNote: 'Arrived at Beirut sorting hub', at: '' },
    { status: 'OutForDelivery', locationNote: 'On its way to Locker Verdun L2', at: '' },
  ],
}

type TrackState = { kind: 'idle' } | { kind: 'loading' } | { kind: 'error'; message: string } | { kind: 'result'; data: Tracking }

function TrackingSection() {
  const [code, setCode] = useState('')
  const [state, setState] = useState<TrackState>({ kind: 'idle' })
  const [last, setLast] = useState<Tracking | null>(null)

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    const c = code.trim().toUpperCase()
    if (!c) { setState({ kind: 'error', message: 'Enter a tracking number. It starts with SP.' }); return }
    setState({ kind: 'loading' })
    try {
      const data = await api<Tracking>(`/parcels/track/${encodeURIComponent(c)}`)
      setLast(data)
      setState({ kind: 'result', data })
    } catch (err) {
      setState({ kind: 'error', message: (err as Error).message })
    }
  }

  // Keep showing the last real result while a new search loads; otherwise the labelled example.
  const shown = state.kind === 'result' ? state.data : last ?? EXAMPLE
  const isExample = shown === EXAMPLE
  const latest = shown.history[shown.history.length - 1]

  return (
    <section className="section track-section" id="track">
      <div className="wrap">
        <Reveal className="track-shell">
          <div className="track-glow" aria-hidden />
          <div className="track-intro">
            <span className="kicker">Tracking</span>
            <h2>Where’s my parcel?</h2>
            <p>Enter the tracking number from your label or notification. You’ll see every scan, from the drop-off counter to the pickup shelf. No account needed.</p>
            <form className="track-form" onSubmit={submit}>
              <div className="input-icon">
                <i className="ti ti-barcode" />
                <input className="input input-lg mono" placeholder="SP12345678" value={code} aria-label="Tracking number"
                  onChange={(e) => { setCode(e.target.value); if (state.kind === 'error') setState({ kind: 'idle' }) }} />
              </div>
              <button className="btn btn-primary btn-lg" type="submit" disabled={state.kind === 'loading'}>
                {state.kind === 'loading' ? <Spinner /> : <i className="ti ti-radar" />} Track
              </button>
            </form>
            {state.kind === 'error' && <p className="track-error" role="alert"><i className="ti ti-alert-circle" /> {state.message}</p>}
          </div>

          <div className={`track-result ${state.kind === 'loading' ? 'busy' : ''}`} aria-live="polite">
            <div className="tr-card" key={shown.trackingNumber}>
              <div className="tr-head">
                <div>
                  <small>{isExample ? 'Example of what you’ll see' : 'Tracking number'}</small>
                  <b className="mono">{isExample ? 'SP········' : shown.trackingNumber}</b>
                </div>
                {isExample ? <span className="badge gray">Example</span> : <StatusPill status={shown.status} />}
              </div>
              <div className="tr-progress"><ParcelProgress status={shown.status} /></div>
              <div className="tr-grid">
                <div className="tr-cell">
                  <span className="tr-ic"><i className="ti ti-map-pin" /></span>
                  <div><small>Pickup point</small><b>{shown.pickupPoint}</b><span>{shown.pickupAddress}</span></div>
                </div>
                <div className="tr-cell">
                  <span className="tr-ic"><i className={`ti ti-${statusIcon(latest?.status ?? shown.status)}`} /></span>
                  <div>
                    <small>Latest update</small>
                    <b>{statusLabel(latest?.status ?? shown.status)}</b>
                    <span>{latest?.locationNote}{!isExample && latest?.at ? ` · ${formatDate(latest.at, true)}` : ''}</span>
                  </div>
                </div>
              </div>
              {!isExample && shown.status === 'ReadyForPickup' && shown.pickupDeadline && (
                <div className="alert alert-warn" style={{ margin: '0 24px 18px' }}><i className="ti ti-clock" /><div>Collect before <b>{formatDate(shown.pickupDeadline)}</b>.</div></div>
              )}
              <div className="tr-foot">
                {isExample
                  ? <span><i className="ti ti-info-circle" /> Sample data. Search a real tracking number to see your parcel.</span>
                  : <Link to={`/track/${shown.trackingNumber}`}>See the full history <i className="ti ti-arrow-right" /></Link>}
              </div>
            </div>
          </div>
        </Reveal>
      </div>
    </section>
  )
}

// ---------------------------------------------------------------------------
// Benefits
// ---------------------------------------------------------------------------

function Benefits() {
  return (
    <section className="section benefits-section">
      <div className="wrap">
        <Reveal className="section-head">
          <span className="kicker">Built for both sides of the counter</span>
          <h2>Better for senders, and good business for partners</h2>
        </Reveal>
        <div className="benefits with-photo">
          <Reveal className="benefit-photo" delay={0}>
            <img src="/images/courier.jpg" alt="A Snappick courier in uniform holding a branded parcel next to a delivery van" loading="lazy" width={800} height={1200} />
            <span className="photo-chip"><i className="ti ti-shield-check" /> Tracked from drop-off to pickup</span>
          </Reveal>
          <Reveal className="benefit" delay={0}>
            <span className="badge orange"><i className="ti ti-user" /> For customers</span>
            <h3>Ship smarter, collect when it suits you</h3>
            <ul>
              <li><i className="ti ti-circle-check" /><span><b>Fixed prices by size.</b> Know the cost before you book. Pay online or in cash at drop-off.</span></li>
              <li><i className="ti ti-circle-check" /><span><b>Live tracking.</b> Every scan is recorded and visible on your timeline.</span></li>
              <li><i className="ti ti-circle-check" /><span><b>Secure pickup.</b> Parcels are handed over only with the recipient’s one-time PIN.</span></li>
            </ul>
            <Link to="/signup?role=Client" className="btn btn-primary">Create a free account <i className="ti ti-arrow-right" /></Link>
          </Reveal>
          <Reveal className="benefit dark" delay={140}>
            <span className="badge orange"><i className="ti ti-building-store" /> For partners</span>
            <h3>Turn your counter into a pickup point</h3>
            <ul>
              <li><i className="ti ti-circle-check" /><span><b>Bring in foot traffic.</b> Every collection brings a customer through your door.</span></li>
              <li><i className="ti ti-circle-check" /><span><b>Simple scanning.</b> Receive and hand out parcels with a QR scan and a PIN check.</span></li>
              <li><i className="ti ti-circle-check" /><span><b>Capacity under control.</b> See your shelf load and expiring parcels at a glance.</span></li>
            </ul>
            <Link to="/partners" className="btn">Become a partner <i className="ti ti-arrow-right" /></Link>
          </Reveal>
        </div>
      </div>
    </section>
  )
}

// ---------------------------------------------------------------------------
// Pricing (also used on /pricing)
// ---------------------------------------------------------------------------

// A parcel drawn at a size proportional to its tier, so the cards read at a glance.
function SizeBox({ tier }: { tier: number }) {
  const s = [0.52, 0.68, 0.84, 1][Math.min(tier, 3)]!
  return (
    <svg viewBox="0 0 120 100" className="size-box" aria-hidden>
      <ellipse cx="60" cy="92" rx={44 * s} ry="5" fill="#14213D" opacity=".08" />
      <g className="size-box-parcel" transform={`translate(60 88) scale(${s}) translate(-60 -88)`}>
        <path d="M60 8 L104 30 L60 52 L16 30 Z" fill="#FFB596" />
        <path d="M16 30 L60 52 L60 92 L16 70 Z" fill="#FF6B35" />
        <path d="M104 30 L60 52 L60 92 L104 70 Z" fill="#EC5A24" />
        <path d="M38 19 L82 41 L82 56 L74 52 L74 45 L30 23 Z" fill="#fff" opacity=".55" />
      </g>
    </svg>
  )
}

// Photos of the branded boxes, with their dimensions, for the standard sizes.
const BOX_PHOTOS = ['s', 'm', 'l', 'xl']

export function PriceGrid({ services }: { services: ParcelSize[] | null }) {
  if (!services) return <div className="price-grid">{[0, 1, 2, 3].map((i) => <div key={i} className="price-card"><div className="skel" style={{ height: 260 }} /></div>)}</div>
  return (
    <div className="price-grid">
      {services.map((s, i) => (
        <Reveal className="price-card" key={s.parcelSizeId} delay={i * 90}>
          <div className="pc-visual">
            {BOX_PHOTOS.includes(s.code.toLowerCase())
              ? <img className="pc-photo" src={`/images/box-${s.code.toLowerCase()}.png`} alt={`${s.name} Snappick box, ${s.sizeLabel.split('·')[1]?.trim() ?? ''}`} loading="lazy" width={436} height={280} />
              : <SizeBox tier={i} />}
            <span className="pc-size">{s.code}</span>
          </div>
          <div className="pc-body">
            <b className="pc-name">{s.name}</b>
            <span className="pc-dims">{s.sizeLabel.split('·')[1]?.trim() ?? s.sizeLabel}</span>
            <div className="pc-price"><small className="pc-from">from</small>{money(s.basePrice)}<small>/ parcel</small></div>
            <span className="pc-service">Standard service</span>
            <div className="pc-meta"><i className="ti ti-weight" /> Up to {s.maxWeightKg} kg</div>
          </div>
        </Reveal>
      ))}
    </div>
  )
}

function Pricing({ services }: { services: ParcelSize[] | null }) {
  return (
    <section className="section pricing-section">
      <div className="wrap">
        <Reveal className="section-head center">
          <span className="kicker">Pricing</span>
          <h2>Priced by size, anywhere</h2>
          <p>No zones. Pick the size that fits, then choose Economy, Standard, or Express.</p>
        </Reveal>
        <PriceGrid services={services} />
        <Reveal className="pricing-note" delay={200}>
          <span><i className="ti ti-qrcode" /> QR label included</span>
          <span><i className="ti ti-shield-check" /> PIN-protected pickup</span>
          <span><i className="ti ti-cash" /> Pay online or at drop-off</span>
        </Reveal>
      </div>
    </section>
  )
}

// ---------------------------------------------------------------------------
// Closing call to action
// ---------------------------------------------------------------------------

function Closing() {
  const [ref, inView] = useInView<HTMLElement>(0.3)
  return (
    <section ref={ref} className={`closing ${inView ? 'in' : ''}`}>
      <div className="closing-glow" aria-hidden />
      <svg className="closing-route" viewBox="0 0 1440 420" preserveAspectRatio="none" aria-hidden>
        <path className="route-back" d="M-20 120 C 300 60, 520 200, 820 150 S 1240 70, 1460 130" pathLength={1} />
        <path className="route-back comet slow" d="M-20 120 C 300 60, 520 200, 820 150 S 1240 70, 1460 130" pathLength={1} />
        <path d="M-20 300 C 240 300, 300 400, 620 392 S 1080 330, 1460 404" pathLength={1} />
        {/* A parcel pulse that keeps travelling along the route after it has drawn. */}
        <path className="comet" d="M-20 300 C 240 300, 300 400, 620 392 S 1080 330, 1460 404" pathLength={1} />
        <path className="comet trail" d="M-20 300 C 240 300, 300 400, 620 392 S 1080 330, 1460 404" pathLength={1} />
      </svg>
      <Reveal className="wrap closing-inner">
        <h2>Your next parcel is <em>one drop-off away.</em></h2>
        <p>Create an account in a minute, book your shipment, and hand it in at the pickup point around the corner.</p>
        <div className="hero-ctas">
          <Link to="/signup" className="btn btn-primary btn-lg">Create a free account <i className="ti ti-arrow-right" /></Link>
          <Link to="/pickup-points" className="btn btn-lg btn-on-dark"><i className="ti ti-map-pin" /> Find a pickup point</Link>
        </div>
      </Reveal>
    </section>
  )
}

export default function Home() {
  const { data: services } = useApi<ParcelSize[]>('/parcel-sizes')
  const { data: points } = useApi<PickupPoint[]>('/pickup-points')
  return (
    <>
      <Hero points={points} services={services} />
      <HowItWorks />
      <TrackingSection />
      <Benefits />
      <Pricing services={services} />
      <Closing />
    </>
  )
}
