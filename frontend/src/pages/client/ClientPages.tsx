import { useEffect, useMemo, useState, type FormEvent } from 'react'
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom'
import { QRCodeSVG } from 'qrcode.react'
import { api, openFile } from '../../api'
import { useAuth } from '../../auth'
import { DashboardHeader } from '../../components/AppLayout'
import {
  CapacityBar, Deadline, ErrorBox, formatDate, money, ParcelProgress, ParcelTable, serviceLabel, StatusPill, statusLabel, timeAgo, Timeline, useApi,
} from '../../components/common'
import { JourneyMap, PointsMap } from '../../components/maps'
import { LogoMark } from '../../components/PublicLayout'
import { Alert, CardHead, EmptyState, PageHeader, Pager, SkeletonRows, Spinner, useConfirm, usePagination, useToast } from '../../components/ui'
import type { NotificationItem, ParcelDetail, ParcelSize, ParcelSummary, Payment, PickupPoint, PriceQuote, PricingRule } from '../../types'

// ===================== Dashboard =====================

export function ClientHome() {
  const { user } = useAuth()
  const { data } = useApi<ParcelSummary[]>('/parcels/mine')
  const { data: received } = useApi<ParcelSummary[]>('/parcels/mine?direction=received')
  const waiting = received?.filter((p) => p.status === 'ReadyForPickup') ?? []

  return (
    <>
      <DashboardHeader action={<Link to="/client/send" className="btn btn-primary"><i className="ti ti-plus" /> Send a parcel</Link>} />
      <div className="grid-main">
        <div className="card">
          <CardHead title="Recent shipments" description="Parcels you sent or are receiving." actions={<Link to="/client/shipments" className="btn btn-sm">View all</Link>} />
          <ParcelTable parcels={data?.slice(0, 6) ?? null} empty="No shipments yet" searchable={false} linkBase="/client/parcels" pageSize={6}
            columns={['route', 'status']} emptyIcon="packages" />
          {data?.length === 0 && (
            <div style={{ textAlign: 'center', paddingBottom: 28, marginTop: -24 }}>
              <Link to="/client/send" className="btn btn-primary btn-sm"><i className="ti ti-plus" /> Send your first parcel</Link>
            </div>
          )}
        </div>
        <div className="stack">
          <div className="card">
            <CardHead title="Waiting for you" description="Parcels ready at a pickup point." />
            {!received ? <SkeletonRows rows={2} cols={2} /> : waiting.length === 0 ? (
              <EmptyState icon="package" title="Nothing to collect" text="We'll notify you when a parcel arrives at your pickup point." />
            ) : (
              <div>
                {waiting.map((p) => (
                  <Link key={p.parcelId} to={`/client/parcels/${p.parcelId}`} className="notif" style={{ textDecoration: 'none' }}>
                    <span className="ni" style={{ background: 'var(--orange-50)', color: 'var(--orange-600)' }}><i className="ti ti-package" /></span>
                    <div className="nb" style={{ color: 'var(--text)' }}>
                      <b className="mono">{p.trackingNumber}</b>
                      <div className="faint" style={{ fontSize: 13 }}>{p.pickupPoint}</div>
                    </div>
                    <Deadline iso={p.pickupDeadline} />
                  </Link>
                ))}
              </div>
            )}
          </div>
          <div className="card card-pad" style={{ background: 'var(--navy)', borderColor: 'var(--navy)', color: '#fff' }}>
            <b style={{ fontSize: 15 }}>Hi {user?.name.split(' ')[0]}, need a pickup point?</b>
            <p style={{ color: '#b8c1d6', fontSize: 13.5, marginTop: 6 }}>Find partner shops and lockers near you, with their free space.</p>
            <Link to="/client/pickup-points" className="btn btn-primary btn-sm" style={{ marginTop: 14 }}><i className="ti ti-map-pin" /> Find pickup points</Link>
          </div>
        </div>
      </div>
    </>
  )
}

// ===================== Send a parcel (3-step wizard) =====================

const STEPS = ['Parcel', 'Recipient and route', 'Review and pay'] as const

const byCity = (list: PickupPoint[]) =>
  list.reduce<Record<string, PickupPoint[]>>((acc, p) => { (acc[p.city] ??= []).push(p); return acc }, {})
const PAYMENTS: [string, string, string, string][] = [
  ['Card', 'credit-card', 'Card', 'Paid now'],
  ['Wallet', 'wallet', 'Wallet', 'Paid now'],
  ['Cash', 'cash', 'Cash', 'Pay at drop-off'],
]
// Icon per pricing model, so admin-created service types get a fitting icon too.
const SERVICE_ICONS: Record<string, string> = { Standard: 'truck', Express: 'bolt', Economy: 'leaf', ReturnShipment: 'arrow-back-up' }

export function SendParcel() {
  const { data: sizes } = useApi<ParcelSize[]>('/parcel-sizes')
  const { data: services } = useApi<PricingRule[]>('/service-types')
  const { data: points } = useApi<PickupPoint[]>('/pickup-points')
  const [step, setStep] = useState(0)
  const [form, setForm] = useState({
    parcelSizeId: '', serviceTypeId: '', weightKg: '', insured: false, declaredValue: '',
    recipientName: '', recipientPhone: '', recipientEmail: '', dropoffAgentId: '', pickupAgentId: '', paymentMethod: 'Card',
  })
  const [quote, setQuote] = useState<PriceQuote | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const navigate = useNavigate()
  const toast = useToast()
  const set = <K extends keyof typeof form>(k: K, v: (typeof form)[K]) => { setForm((f) => ({ ...f, [k]: v })); setError(null) }

  const size = sizes?.find((s) => String(s.parcelSizeId) === form.parcelSizeId)
  // Until the customer picks one, the first service offered (Standard) is selected.
  const serviceId = form.serviceTypeId || String(services?.[0]?.pricingRuleId ?? '')
  const service = services?.find((s) => String(s.pricingRuleId) === serviceId)
  const dropoff = points?.find((p) => String(p.agentId) === form.dropoffAgentId)
  const pickup = points?.find((p) => String(p.agentId) === form.pickupAgentId)
  const weight = Number(form.weightKg)
  const declared = Number(form.declaredValue)

  // Live price from the API's pricing strategies whenever the parcel details change.
  useEffect(() => {
    if (!size || !(weight > 0) || weight > size.maxWeightKg || (form.insured && !(declared > 0))) { setQuote(null); return }
    let stale = false
    const t = setTimeout(() => {
      api<PriceQuote>('/parcels/quote', {
        body: { parcelSizeId: size.parcelSizeId, serviceTypeId: Number(serviceId), weightKg: weight, declaredValue: form.insured ? declared : null, insured: form.insured },
      }).then((q) => { if (!stale) setQuote(q) }).catch(() => { if (!stale) setQuote(null) })
    }, 250)
    return () => { stale = true; clearTimeout(t) }
  }, [size, serviceId, weight, form.insured, declared])

  // Validates the current step before moving on.
  const check = (s: number): string | null => {
    if (s === 0) {
      if (!size) return 'Choose a parcel size.'
      if (!form.weightKg || !(weight > 0)) return 'Enter the parcel weight.'
      if (weight > size.maxWeightKg) return `${size.name} parcels can weigh at most ${size.maxWeightKg} kg. Choose a bigger size.`
      if (form.insured && !(declared > 0)) return 'Enter the value of the contents to insure them.'
    }
    if (s === 1) {
      if (form.recipientName.trim().length < 2) return "Enter the recipient's full name."
      if (form.recipientPhone.replace(/\D/g, '').length < 6) return "Enter the recipient's phone number."
      if (!/^\S+@\S+\.\S+$/.test(form.recipientEmail.trim())) return "Enter the recipient's email address."
      if (!dropoff) return 'Choose where you’ll drop the parcel off.'
      if (!pickup) return 'Choose where the recipient will collect it.'
      if (dropoff.agentId === pickup.agentId) return 'The pickup point must be different from the drop-off point.'
    }
    return null
  }
  const next = () => { const e = check(step); if (e) setError(e); else { setError(null); setStep(step + 1) } }

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (step < 2) { next(); return }
    const problem = check(0) ?? check(1)
    if (problem) { setError(problem); return }
    setBusy(true)
    setError(null)
    try {
      const created = await api<ParcelDetail>('/parcels', {
        body: {
          recipientName: form.recipientName.trim(), recipientPhone: form.recipientPhone.trim(), recipientEmail: form.recipientEmail.trim(),
          dropoffAgentId: Number(form.dropoffAgentId), pickupAgentId: Number(form.pickupAgentId),
          parcelSizeId: Number(form.parcelSizeId), serviceTypeId: Number(serviceId), weightKg: weight,
          declaredValue: form.insured ? declared : null, insured: form.insured, paymentMethod: form.paymentMethod,
        },
      })
      toast.success('Shipment booked', `Tracking number ${created.parcel.trackingNumber}`)
      navigate(`/client/parcels/${created.parcel.parcelId}?new=1`)
    } catch (err) {
      setError((err as Error).message)
    } finally {
      setBusy(false)
    }
  }

  const pointSelect = (id: string, value: string, onChange: (v: string) => void, placeholder: string, exclude?: string) => (
    <select id={id} value={value} onChange={(e) => onChange(e.target.value)}>
      <option value="">{placeholder}</option>
      {Object.entries(byCity(points ?? [])).map(([city, list]) => (
        <optgroup key={city} label={city}>
          {list.map((p) => {
            const full = p.currentLoad >= p.maxCapacity
            return (
              <option key={p.agentId} value={p.agentId} disabled={full || String(p.agentId) === exclude}>
                {p.pointName} · {p.pointType}{full ? ' (full)' : ''}
              </option>
            )
          })}
        </optgroup>
      ))}
    </select>
  )

  return (
    <>
      <PageHeader title="Send a parcel" description="Book in three quick steps, then drop the parcel off at the point you choose." />
      <div className="stepper" aria-label="Progress">
        {STEPS.map((label, i) => (
          <button key={label} type="button" className={`step-chip ${i === step ? 'on' : i < step ? 'done' : ''}`} disabled={i > step}
            onClick={() => i < step && setStep(i)} aria-current={i === step ? 'step' : undefined}>
            <span className="n">{i < step ? <i className="ti ti-check" /> : i + 1}</span>{label}
          </button>
        ))}
      </div>

      <form onSubmit={submit} className="grid-main">
        <div className="card card-pad">
          <ErrorBox message={error} />

          {step === 0 && (
            <>
              <div className="form-section">
                <h3>Parcel size</h3>
                <span className="help">The base price depends on the size; weight above 1 kg adds a small charge.</span>
                {!sizes ? <div className="skel" style={{ height: 150 }} /> : (
                  <div className="size-grid" role="radiogroup" aria-label="Parcel size">
                    {sizes.map((s) => {
                      const on = form.parcelSizeId === String(s.parcelSizeId)
                      return (
                        <label key={s.parcelSizeId} className={`size-opt ${on ? 'on' : ''}`}>
                          <input type="radio" name="size" value={s.parcelSizeId} checked={on} onChange={(e) => set('parcelSizeId', e.target.value)} />
                          <i className="ti ti-circle-check tick" />
                          <span className="sz">{s.code}</span>
                          <b>{s.name}</b>
                          <span className="help">{s.sizeLabel.split('·')[1]?.trim()}</span>
                          <span className="help">Up to {s.maxWeightKg} kg</span>
                          <span className="price"><small>from</small>{money(s.basePrice)}</span>
                        </label>
                      )
                    })}
                  </div>
                )}
              </div>
              <div className="form-section">
                <h3>Service</h3>
                <span className="help">How fast it travels to the pickup point.</span>
                {!services ? <div className="skel" style={{ height: 90 }} /> : (
                  <div className="service-grid cols-4" role="radiogroup" aria-label="Service type">
                    {services.map((s) => {
                      const on = serviceId === String(s.pricingRuleId)
                      return (
                        <label key={s.pricingRuleId} className={`size-opt ${on ? 'on' : ''}`} style={{ padding: 14 }}>
                          <input type="radio" name="service" value={s.pricingRuleId} checked={on} onChange={() => set('serviceTypeId', String(s.pricingRuleId))} />
                          <i className="ti ti-circle-check tick" />
                          <span className="sz" style={{ width: 34, height: 34, marginBottom: 6 }}><i className={`ti ti-${SERVICE_ICONS[s.pricingModel] ?? 'truck'}`} /></span>
                          <b>{s.displayName}</b>
                          <span className="help">{s.description}</span>
                        </label>
                      )
                    })}
                  </div>
                )}
              </div>
              <div className="form-section">
                <div className="form-grid">
                  <div className="field" style={{ marginBottom: 0 }}>
                    <label htmlFor="weight">Weight <span className="req">*</span></label>
                    <div style={{ position: 'relative' }}>
                      <input id="weight" type="number" step="0.01" min="0.01" inputMode="decimal" placeholder="0.00" value={form.weightKg}
                        onChange={(e) => set('weightKg', e.target.value)} style={{ paddingRight: 42 }} />
                      <span className="faint" style={{ position: 'absolute', right: 12, top: 10, fontSize: 14 }}>kg</span>
                    </div>
                    {size && <span className="help">Maximum {size.maxWeightKg} kg for {size.name.toLowerCase()} parcels.</span>}
                  </div>
                  <div className="field" style={{ marginBottom: 0 }}>
                    <label htmlFor="declared">Value of contents {form.insured && <span className="req">*</span>}</label>
                    <div style={{ position: 'relative' }}>
                      <span className="faint" style={{ position: 'absolute', left: 12, top: 10, fontSize: 14 }}>$</span>
                      <input id="declared" type="number" step="0.01" min="0" inputMode="decimal" placeholder="0.00" value={form.declaredValue}
                        onChange={(e) => set('declaredValue', e.target.value)} style={{ paddingLeft: 26 }} />
                    </div>
                    <label className="check" style={{ marginTop: 8 }}>
                      <input type="checkbox" checked={form.insured} onChange={(e) => set('insured', e.target.checked)} />
                      <span>Insure the contents{service ? ` (${service.insuranceRatePercent}% of the value, min ${money(service.minInsuranceFee)})` : ''}</span>
                    </label>
                  </div>
                </div>
              </div>
            </>
          )}

          {step === 1 && (
            <>
              <div className="form-section">
                <h3>Recipient</h3>
                <span className="help">The recipient doesn't need an account. We email them the tracking link, and the pickup code when the parcel is ready.</span>
                <div className="form-grid">
                  <div className="field">
                    <label htmlFor="rname">Full name <span className="req">*</span></label>
                    <input id="rname" autoComplete="off" value={form.recipientName} onChange={(e) => set('recipientName', e.target.value)} />
                  </div>
                  <div className="field">
                    <label htmlFor="rphone">Phone <span className="req">*</span></label>
                    <input id="rphone" type="tel" autoComplete="off" placeholder="+961 …" value={form.recipientPhone} onChange={(e) => set('recipientPhone', e.target.value)} />
                  </div>
                </div>
                <div className="field" style={{ marginBottom: 0 }}>
                  <label htmlFor="recipient">Email <span className="req">*</span></label>
                  <div className="input-icon"><i className="ti ti-mail" />
                    <input id="recipient" type="email" autoComplete="off" placeholder="name@example.com" value={form.recipientEmail} onChange={(e) => set('recipientEmail', e.target.value)} />
                  </div>
                </div>
              </div>
              <div className="form-section">
                <h3>Pickup points</h3>
                <span className="help">Pick from the lists, or click a point on the map to make it the pickup point. Full points can't be selected.</span>
                <div className="form-grid">
                  <div className="field">
                    <label htmlFor="dropoff">Drop-off point <span className="req">*</span></label>
                    {pointSelect('dropoff', form.dropoffAgentId, (v) => set('dropoffAgentId', v), 'Where you’ll hand it in', form.pickupAgentId)}
                    {dropoff && <span className="help"><i className="ti ti-map-pin" /> {dropoff.address}, {dropoff.city}{dropoff.openingHours && ` · ${dropoff.openingHours}`}</span>}
                  </div>
                  <div className="field">
                    <label htmlFor="pickup">Pickup point <span className="req">*</span></label>
                    {pointSelect('pickup', form.pickupAgentId, (v) => set('pickupAgentId', v), 'Where they’ll collect it', form.dropoffAgentId)}
                    {pickup && <div style={{ marginTop: 4 }}><CapacityBar used={pickup.currentLoad} max={pickup.maxCapacity} /></div>}
                  </div>
                </div>
                {points && points.length > 0 && (
                  <PointsMap points={points} height={280} selectedId={pickup?.agentId ?? dropoff?.agentId ?? null} onSelect={pickFromMap} />
                )}
              </div>
            </>
          )}

          {step === 2 && (
            <div className="form-section">
              <h3>Payment method</h3>
              <span className="help">Card and wallet payments are charged when you book.</span>
              <div className="pay-opts" role="radiogroup" aria-label="Payment method">
                {PAYMENTS.map(([value, icon, label, sub]) => {
                  const on = form.paymentMethod === value
                  return (
                    <label key={value} className={`size-opt ${on ? 'on' : ''}`} style={{ padding: 14 }}>
                      <input type="radio" name="pay" value={value} checked={on} onChange={() => set('paymentMethod', value)} />
                      <i className="ti ti-circle-check tick" />
                      <span className="sz" style={{ width: 34, height: 34, marginBottom: 6 }}><i className={`ti ti-${icon}`} /></span>
                      <b>{label}</b>
                      <span className="help">{sub}</span>
                    </label>
                  )
                })}
              </div>
            </div>
          )}

          <div style={{ display: 'flex', justifyContent: 'space-between', gap: 10, marginTop: 24, paddingTop: 20, borderTop: '1px solid var(--border)' }}>
            {step > 0 ? <button type="button" className="btn" onClick={() => { setStep(step - 1); setError(null) }}><i className="ti ti-arrow-left" /> Back</button> : <span />}
            {step < 2
              ? <button type="submit" className="btn btn-dark">Continue <i className="ti ti-arrow-right" /></button>
              : <button type="submit" className="btn btn-primary" disabled={busy || !quote}>{busy ? <><Spinner /> Booking…</> : <><i className="ti ti-check" /> Book and pay {quote && money(quote.total)}</>}</button>}
          </div>
        </div>

        <aside className="summary" aria-label="Order summary">
          <b style={{ fontSize: 15 }}>Summary</b>
          <div style={{ marginTop: 12 }}>
            <div className="summary-row"><span>Size</span><span>{size ? `${size.code} · ${size.name}` : '—'}</span></div>
            <div className="summary-row"><span>Service</span><span>{service?.displayName ?? '—'}</span></div>
            <div className="summary-row"><span>Weight</span><span>{form.weightKg ? `${form.weightKg} kg` : '—'}</span></div>
            <div className="summary-row"><span>Recipient</span><span style={{ wordBreak: 'break-word' }}>{form.recipientName || '—'}</span></div>
            <div className="summary-row"><span>Drop-off</span><span>{dropoff?.pointName ?? '—'}</span></div>
            <div className="summary-row"><span>Pickup</span><span>{pickup?.pointName ?? '—'}</span></div>
            <div className="summary-row"><span>Payment</span><span>{form.paymentMethod}</span></div>
          </div>
          {quote && (
            <div className="quote-lines" style={{ marginTop: 12, paddingTop: 12, borderTop: '1px dashed var(--border)' }}>
              <div className="summary-row"><span>Base price</span><span>{money(quote.basePrice)}</span></div>
              {quote.weightCharge > 0 && <div className="summary-row"><span>Weight</span><span>{money(quote.weightCharge)}</span></div>}
              {quote.serviceAdjustment !== 0 && <div className="summary-row"><span>{quote.serviceName}</span><span>{quote.serviceAdjustment > 0 ? '+' : '−'}{money(Math.abs(quote.serviceAdjustment))}</span></div>}
              {quote.insurance > 0 && <div className="summary-row"><span>Insurance</span><span>{money(quote.insurance)}</span></div>}
            </div>
          )}
          <div className="summary-total"><span className="muted">Total</span>{quote ? <b>{money(quote.total)}</b> : <span className="faint">Choose size and weight</span>}</div>
          {quote && <p className="help" style={{ marginTop: 12 }}><i className="ti ti-truck" /> Usually at the pickup point in {quote.deliveryDays} day{quote.deliveryDays === 1 ? '' : 's'}.</p>}
        </aside>
      </form>
    </>
  )

  function pickFromMap(p: PickupPoint) {
    if (p.currentLoad >= p.maxCapacity || String(p.agentId) === form.dropoffAgentId) return
    set('pickupAgentId', String(p.agentId))
  }
}

// ===================== Shipments =====================

export function Shipments() {
  const [tab, setTab] = useState<'all' | 'sent' | 'received'>('all')
  const [status, setStatus] = useState('')
  const { data, error } = useApi<ParcelSummary[]>(`/parcels/mine?direction=${tab}`)
  const statuses = useMemo(() => [...new Set(data?.map((p) => p.status))], [data])
  const filtered = status ? data?.filter((p) => p.status === status) ?? null : data

  return (
    <>
      <PageHeader title="My shipments" description="Parcels you sent and parcels coming to you."
        actions={<Link to="/client/send" className="btn btn-primary"><i className="ti ti-plus" /> Send a parcel</Link>} />
      <div className="card">
        <div className="tabs" role="tablist">
          {(['all', 'sent', 'received'] as const).map((t) => (
            <button key={t} role="tab" aria-selected={tab === t} className={`tab ${tab === t ? 'on' : ''}`} onClick={() => { setTab(t); setStatus('') }}>
              {{ all: 'All', sent: 'Sent', received: 'Received' }[t]}
              {tab === t && data && <span className="count">{data.length}</span>}
            </button>
          ))}
        </div>
        <ErrorBox message={error} />
        <ParcelTable parcels={filtered} empty={tab === 'received' ? 'No parcels coming to you' : 'No shipments yet'} linkBase="/client/parcels"
          columns={['route', tab === 'received' ? 'sender' : 'recipient', 'price', 'status']} emptyIcon="packages"
          toolbar={statuses.length > 1 && (
            <select className="input" style={{ width: 190, height: 36 }} value={status} onChange={(e) => setStatus(e.target.value)} aria-label="Filter by status">
              <option value="">All statuses</option>
              {statuses.map((s) => <option key={s} value={s}>{statusLabel(s)}</option>)}
            </select>
          )} />
      </div>
    </>
  )
}

// ===================== Parcel detail =====================

/** Buttons that open the PDF documents available for a parcel. */
export function DocumentButtons({ data }: { data: ParcelDetail }) {
  const toast = useToast()
  const [busy, setBusy] = useState<string | null>(null)
  const p = data.parcel
  const docs: [string, string, string, boolean][] = [
    ['label', 'printer', 'Shipping label', !!data.qrCode && p.status !== 'Cancelled'],
    ['pickup-proof', 'file-certificate', 'Proof of pickup', data.hasPickupProof],
    ['return-report', 'file-report', 'Return report', data.hasReturnReport && !!data.qrCode],
  ]
  const open = async (kind: string) => {
    setBusy(kind)
    try {
      await openFile(`/parcels/${p.parcelId}/${kind}`, `snappick-${kind}-${p.trackingNumber}.pdf`)
    } catch (e) {
      toast.error('Couldn’t open the document', (e as Error).message)
    } finally {
      setBusy(null)
    }
  }
  return (
    <>
      {docs.filter((d) => d[3]).map(([kind, icon, label]) => (
        <button key={kind} className="btn" onClick={() => open(kind)} disabled={busy !== null}>
          {busy === kind ? <Spinner /> : <i className={`ti ti-${icon}`} />} {label}
        </button>
      ))}
    </>
  )
}

export function ParcelDetailPage() {
  const { id } = useParams()
  const [params] = useSearchParams()
  const { data, error, reload } = useApi<ParcelDetail>(`/parcels/${id}`)
  const confirm = useConfirm()
  const toast = useToast()
  const isNew = params.has('new')

  if (error) return <ErrorBox message={error} />
  if (!data) return <div className="card"><SkeletonRows rows={6} /></div>
  const p = data.parcel
  const isSender = !!data.qrCode

  const cancel = async () => {
    const ok = await confirm({
      title: 'Cancel this shipment?', danger: true, confirmLabel: 'Cancel shipment',
      message: <>Parcel <b className="mono">{p.trackingNumber}</b> will be cancelled. If you already paid, the amount is refunded.</>,
    })
    if (ok === null) return
    try {
      await api(`/parcels/${p.parcelId}/cancel`, { method: 'POST' })
      toast.success('Shipment cancelled')
      reload()
    } catch (e) {
      toast.error('Couldn’t cancel', (e as Error).message)
    }
  }

  return (
    <>
      <div style={{ marginBottom: 14 }}>
        <Link to="/client/shipments" className="btn btn-ghost btn-sm" style={{ marginLeft: -10 }}><i className="ti ti-arrow-left" /> My shipments</Link>
      </div>
      <PageHeader
        title={<span style={{ display: 'inline-flex', alignItems: 'center', gap: 12, flexWrap: 'wrap' }}><span className="mono">{p.trackingNumber}</span><StatusPill status={p.status} /></span>}
        description={<>{p.dropoffPoint} <i className="ti ti-arrow-right" style={{ fontSize: 13 }} /> {p.pickupPoint}</>}
        actions={<>
          <DocumentButtons data={data} />
          {data.canCancel && <button className="btn btn-danger" onClick={cancel}><i className="ti ti-x" /> Cancel</button>}
        </>}
      />
      {isNew && <Alert tone="success">Shipment booked. Print the label (or show the QR code below) and bring the parcel to <b>{p.dropoffPoint}</b>.</Alert>}

      <div className="card card-pad" style={{ marginBottom: 20 }}>
        <ParcelProgress status={p.status} />
        {p.currentLocation && <p className="muted" style={{ fontSize: 14, marginTop: 14, textAlign: 'center' }}><i className="ti ti-map-pin" /> {p.currentLocation}</p>}
      </div>

      <div className="grid-main">
        <div className="stack">
          {data.pickupPin && (
            <div className="card card-pad" style={{ textAlign: 'center', borderColor: 'var(--orange-100)', boxShadow: '0 0 0 4px var(--orange-50)' }}>
              <span className="badge orange"><i className="ti ti-key" /> Pickup code</span>
              <div className="pin-box" aria-label={`PIN ${data.pickupPin.split('').join(' ')}`}>
                {data.pickupPin.split('').map((d, i) => <span key={i}>{d}</span>)}
              </div>
              <p className="muted" style={{ fontSize: 14 }}>Show this code at <b>{p.pickupPoint}</b>. Collect before <b>{formatDate(p.pickupDeadline)}</b>.</p>
            </div>
          )}
          <div className="card">
            <CardHead title="Where it is" description="Drop-off point, sorting hub and pickup point." />
            <div className="card-body">
              <JourneyMap journey={data.journey} />
              <div className="map-legend">
                <span><i className="ti ti-package" style={{ color: 'var(--orange)' }} /> Your parcel</span>
                <span><i className="ti ti-minus" style={{ color: 'var(--orange)' }} /> Travelled</span>
                <span><i className="ti ti-line-dashed" /> Still to go</span>
              </div>
            </div>
          </div>
          {isSender && data.qrCode && p.status !== 'Cancelled' && (
            <div className="card">
              <CardHead title="Shipping label" description="Show it at the drop-off counter, or print the PDF label and stick it on the parcel." />
              <div className="card-body">
                <div className="label-sheet">
                  <div className="label-top"><b><LogoMark size={22} onDark /> Snappick</b><span>{serviceLabel(p.serviceType)} · {p.parcelSize} · {p.weightKg} kg</span></div>
                  <div className="label-mid">
                    <div className="label-qr"><QRCodeSVG value={data.qrCode} size={132} level="M" /></div>
                    <div>
                      <small className="faint" style={{ fontSize: 11, textTransform: 'uppercase', letterSpacing: '.06em' }}>Tracking number</small>
                      <div className="label-track mono">{p.trackingNumber}</div>
                      <div className="muted" style={{ fontSize: 13, marginTop: 6 }}>Booked {formatDate(p.createdAt)}</div>
                    </div>
                  </div>
                  <div className="label-row">
                    <div><small>From</small><b>{p.senderName}</b><div className="faint">{p.dropoffPoint}</div></div>
                    <div><small>To</small><b>{p.recipientName}</b><div className="faint">{p.pickupPoint}</div></div>
                  </div>
                </div>
              </div>
            </div>
          )}
          <div className="card">
            <CardHead title="Tracking history" />
            <div className="card-body"><Timeline history={data.history} /></div>
          </div>
        </div>
        <div className="card" style={{ alignSelf: 'start' }}>
          <CardHead title="Details" />
          <div className="card-body">
            <dl className="dl">
              <dt>Sender</dt><dd>{p.senderName}</dd>
              <dt>Recipient</dt><dd>{p.recipientName}{data.recipientPhone && <div className="faint" style={{ fontWeight: 400 }}>{data.recipientPhone}</div>}</dd>
              <dt>Drop-off</dt><dd>{p.dropoffPoint}</dd>
              <dt>Pickup</dt><dd>{p.pickupPoint}</dd>
              <dt>Service</dt><dd>{serviceLabel(p.serviceType)}</dd>
              <dt>Parcel</dt><dd>{p.parcelSize} · {p.weightKg} kg</dd>
              {data.insured && <><dt>Insured value</dt><dd>{money(data.declaredValue ?? 0)}</dd></>}
              <dt>Booked</dt><dd>{formatDate(p.createdAt, true)}</dd>
              <dt>Pickup by</dt><dd><Deadline iso={p.pickupDeadline} /></dd>
            </dl>
            <div className="summary" style={{ marginTop: 20 }}>
              <div className="summary-total" style={{ border: 0, margin: 0, padding: 0 }}>
                <span className="muted">Price</span><b style={{ fontSize: 22 }}>{money(p.price)}</b>
              </div>
              {data.paymentStatus && <div style={{ marginTop: 10 }}><StatusPill status={data.paymentStatus} /></div>}
            </div>
          </div>
        </div>
      </div>
    </>
  )
}

// ===================== Notifications =====================

function notifIcon(message: string) {
  const m = message.toLowerCase()
  if (m.includes('ready')) return 'package'
  if (m.includes('collected')) return 'circle-check'
  if (m.includes('dropped off')) return 'package-import'
  if (m.includes('return') || m.includes('deadline')) return 'arrow-back-up'
  return 'bell'
}

export function Notifications() {
  const { data, reload, setData } = useApi<NotificationItem[]>('/notifications')
  const [filter, setFilter] = useState<'all' | 'unread'>('all')
  const toast = useToast()
  const navigate = useNavigate()
  const unread = data?.filter((n) => !n.isRead).length ?? 0
  const list = filter === 'unread' ? data?.filter((n) => !n.isRead) ?? null : data
  const pg = usePagination(list, 12)

  const readAll = async () => {
    await api('/notifications/read-all', { method: 'POST' })
    toast.success('All caught up', 'Notifications marked as read.')
    reload()
  }
  const open = async (n: NotificationItem) => {
    if (!n.isRead) {
      setData((d) => d?.map((x) => (x.notificationId === n.notificationId ? { ...x, isRead: true } : x)) ?? null)
      api(`/notifications/${n.notificationId}/read`, { method: 'POST' }).catch(() => reload())
    }
    if (n.parcelId) navigate(`/client/parcels/${n.parcelId}`)
  }

  return (
    <>
      <PageHeader title="Notifications" description="Updates about parcels you sent and parcels coming to you."
        actions={unread > 0 && <button className="btn" onClick={readAll}><i className="ti ti-checks" /> Mark all as read</button>} />
      <div className="card">
        <div className="tabs" role="tablist">
          <button role="tab" aria-selected={filter === 'all'} className={`tab ${filter === 'all' ? 'on' : ''}`} onClick={() => setFilter('all')}>All</button>
          <button role="tab" aria-selected={filter === 'unread'} className={`tab ${filter === 'unread' ? 'on' : ''}`} onClick={() => setFilter('unread')}>
            Unread {unread > 0 && <span className="count">{unread}</span>}
          </button>
        </div>
        {!list ? <SkeletonRows rows={4} cols={2} /> : list.length === 0 ? (
          <EmptyState icon="bell-off" title={filter === 'unread' ? 'You’re all caught up' : 'No notifications yet'} text="Parcel updates will appear here." />
        ) : (
          <div>
            {pg.pageItems!.map((n) => (
              <div key={n.notificationId} className={`notif ${n.isRead ? '' : 'unread'}`} role="button" tabIndex={0}
                style={{ cursor: n.parcelId || !n.isRead ? 'pointer' : 'default' }}
                onClick={() => open(n)} onKeyDown={(e) => e.key === 'Enter' && open(n)}>
                <span className="ni"><i className={`ti ti-${notifIcon(n.message)}`} /></span>
                <div className="nb">{n.message}<div className="faint" style={{ fontSize: 12.5, marginTop: 4, fontWeight: 400 }}>{timeAgo(n.sentAt)}</div></div>
                {!n.isRead && <span className="unread-dot" aria-label="Unread" />}
              </div>
            ))}
          </div>
        )}
        <Pager {...pg} />
      </div>
    </>
  )
}

// ===================== Payments =====================

export function Payments() {
  const { data } = useApi<Payment[]>('/payments')
  const pg = usePagination(data, 10)
  const paid = data?.filter((p) => p.paymentStatus === 'Paid').reduce((s, p) => s + p.amount, 0) ?? 0
  const pending = data?.filter((p) => p.paymentStatus === 'Pending').reduce((s, p) => s + p.amount, 0) ?? 0
  const refunded = data?.filter((p) => p.paymentStatus === 'Refunded').reduce((s, p) => s + p.amount, 0) ?? 0

  return (
    <>
      <PageHeader title="Payments" description="What you've paid for your shipments." />
      <div className="kpis" style={{ gridTemplateColumns: 'repeat(3, minmax(0, 1fr))' }}>
        {[['Total paid', paid, 'circle-check'], ['Pending (cash at drop-off)', pending, 'clock'], ['Refunded', refunded, 'receipt-refund']].map(([l, v, ic], i) => (
          <div className={`kpi ${i === 0 ? 'accent' : ''}`} key={l as string}>
            <div className="kpi-top"><span className="kpi-label">{l}</span><span className="kpi-icon"><i className={`ti ti-${ic}`} /></span></div>
            {data ? <span className="kpi-value">{money(v as number)}</span> : <span className="skel kpi-skel" />}
          </div>
        ))}
      </div>
      <div className="card">
        <CardHead title="Payment history" />
        {!data ? <SkeletonRows /> : data.length === 0 ? <EmptyState icon="receipt" title="No payments yet" text="Payments appear here when you book a shipment." /> : (
          <div className="table-wrap">
            <table className="table">
              <thead><tr><th>Parcel</th><th>Date</th><th>Method</th><th className="right">Amount</th><th>Status</th></tr></thead>
              <tbody>
                {pg.pageItems!.map((p) => (
                  <tr key={p.paymentId}>
                    <td><Link to={`/client/parcels/${p.parcelId}`} className="strong mono" style={{ color: 'var(--text)' }}>{p.trackingNumber}</Link></td>
                    <td className="muted nowrap">{formatDate(p.createdAt)}</td>
                    <td className="muted"><i className={`ti ti-${p.method === 'Cash' ? 'cash' : p.method === 'Wallet' ? 'wallet' : 'credit-card'}`} /> {p.method}</td>
                    <td className="right strong" style={{ fontVariantNumeric: 'tabular-nums' }}>{money(p.amount)}</td>
                    <td><StatusPill status={p.paymentStatus} /></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        <Pager {...pg} />
      </div>
    </>
  )
}
