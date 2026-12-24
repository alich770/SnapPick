import { useEffect, useMemo, useState, type FormEvent, type ReactNode } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { api } from '../../api'
import { useAuth } from '../../auth'
import { DashboardHeader, refreshDashboard } from '../../components/AppLayout'
import { CapacityBar, ErrorBox, EXCEPTION_TYPES, formatDate, ParcelTable, StatusPill, statusLabel, useApi } from '../../components/common'
import { ScanInput } from '../../components/QrScan'
import { Alert, CardHead, EmptyState, PageHeader, Pager, SearchInput, SkeletonRows, Spinner, useConfirm, usePagination, useToast } from '../../components/ui'
import type { Driver, ParcelSummary, PickupPoint, ScanResult, SortingCenter, Transfer } from '../../types'

// ===================== Shared: report a problem =====================

/** Form used by agents, drivers, hubs and managers to report damaged, lost, or misrouted parcels. */
export function ReportProblemForm({ initialCode = '', types = ['Damaged', 'Lost', 'WrongPickupPoint', 'PickupPointFull', 'DriverDelay'], onDone }: {
  initialCode?: string
  types?: string[]
  onDone?: () => void
}) {
  const [code, setCode] = useState(initialCode)
  const [type, setType] = useState(types[0]!)
  const [description, setDescription] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const toast = useToast()

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!code.trim()) { setError('Scan or type the tracking number.'); return }
    if (description.trim().length < 5) { setError('Describe what happened.'); return }
    setBusy(true)
    setError(null)
    try {
      await api('/exceptions', { body: { code: code.trim(), type, description: description.trim() } })
      toast.success('Problem reported', 'The operations team will review it.')
      setCode('')
      setDescription('')
      onDone?.()
    } catch (err) {
      setError((err as Error).message)
    } finally {
      setBusy(false)
    }
  }

  return (
    <form onSubmit={submit}>
      <ErrorBox message={error} />
      <div className="field">
        <label htmlFor="ex-code">Parcel <span className="req">*</span></label>
        <ScanInput id="ex-code" value={code} onChange={(v) => { setCode(v); setError(null) }} />
      </div>
      <div className="field">
        <label>What's wrong? <span className="req">*</span></label>
        <div className="service-grid" role="radiogroup" aria-label="Problem type">
          {EXCEPTION_TYPES.filter(([v]) => types.includes(v)).map(([v, label, icon]) => (
            <label key={v} className={`size-opt ${type === v ? 'on' : ''}`} style={{ padding: 12 }}>
              <input type="radio" name="ex-type" value={v} checked={type === v} onChange={() => setType(v)} />
              <i className="ti ti-circle-check tick" />
              <span className="sz" style={{ width: 30, height: 30, marginBottom: 4 }}><i className={`ti ti-${icon}`} /></span>
              <b style={{ fontSize: 13.5 }}>{label}</b>
            </label>
          ))}
        </div>
        {(type === 'Damaged' || type === 'Lost') && <span className="help">The parcel is put on hold until an operations manager reviews it.</span>}
      </div>
      <div className="field">
        <label htmlFor="ex-desc">Details <span className="req">*</span></label>
        <textarea id="ex-desc" rows={3} value={description} onChange={(e) => { setDescription(e.target.value); setError(null) }}
          placeholder="Box crushed on one corner, contents rattle…" />
      </div>
      <button className="btn btn-danger-solid" disabled={busy}>{busy ? <Spinner /> : <i className="ti ti-alert-triangle" />} Report problem</button>
    </form>
  )
}

// ===================== Agent (pickup point) =====================

const AGENT_VIEWS: [string, string, string][] = [
  ['shelf', 'On shelf', 'box'],
  ['arrived', 'To shelve', 'truck-delivery'],
  ['incoming', 'On the way', 'truck'],
  ['dropoffs', 'Awaiting driver', 'package-export'],
  ['expiring', 'Expiring soon', 'clock-exclamation'],
  ['returns', 'Returns', 'arrow-back-up'],
]

const AGENT_EMPTY: Record<string, string> = {
  shelf: 'No parcels waiting on your shelf',
  arrived: 'Nothing delivered that still needs shelving',
  incoming: 'No parcels on their way to you',
  dropoffs: 'No drop-offs waiting for a driver',
  expiring: 'Nothing expiring in the next 2 days',
  returns: 'No returns to handle',
}

function AgentParcelList() {
  const [view, setView] = useState('shelf')
  const { data, error } = useApi<ParcelSummary[]>(`/agent/parcels?view=${view}`)
  return (
    <div className="card">
      <div className="tabs" role="tablist">
        {AGENT_VIEWS.map(([v, l, icon]) => (
          <button key={v} role="tab" aria-selected={view === v} className={`tab ${view === v ? 'on' : ''}`} onClick={() => setView(v)}>
            <i className={`ti ti-${icon}`} /> {l} {view === v && data && <span className="count">{data.length}</span>}
          </button>
        ))}
      </div>
      <ErrorBox message={error} />
      <ParcelTable parcels={data} empty={AGENT_EMPTY[view]!} columns={view === 'dropoffs' ? ['sender', 'route', 'status'] : ['recipient', 'deadline', 'status']}
        emptyIcon={AGENT_VIEWS.find(([v]) => v === view)?.[2]}
        actions={view === 'shelf' || view === 'expiring'
          ? (p) => <Link to={`/agent/pickup?code=${p.trackingNumber}`} className="btn btn-sm"><i className="ti ti-hand-grab" /> Hand over</Link>
          : view === 'arrived'
            ? (p) => <Link to={`/agent/receive?code=${p.trackingNumber}`} className="btn btn-sm"><i className="ti ti-box" /> Shelve</Link>
            : undefined} />
    </div>
  )
}

function useMyPoint() {
  const { user } = useAuth()
  const { data, reload } = useApi<PickupPoint[]>('/pickup-points')
  return { point: data?.find((p) => p.agentId === user?.id) ?? null, reload }
}

const isFull = (p: PickupPoint | null) => !!p && p.currentLoad >= p.maxCapacity

/** Shown on the agent's screens when the shelf is full: no new parcels can come in until some are collected. */
function FullShelfAlert({ point }: { point: PickupPoint | null }) {
  if (!isFull(point)) return null
  return (
    <div className="alert alert-error" role="alert">
      <i className="ti ti-box-off" />
      <div>
        <b>Your point is full ({point!.currentLoad} / {point!.maxCapacity} parcels).</b> You can't receive drop-offs or new deliveries,
        and customers can't choose your point, until parcels are collected or sent back. Customer pickups still work.
      </div>
    </div>
  )
}

export function AgentHome() {
  const { point } = useMyPoint()
  return (
    <>
      <FullShelfAlert point={point} />
      <DashboardHeader action={<>
        <Link to="/agent/dropoff" className="btn"><i className="ti ti-package-import" /> Receive drop-off</Link>
        <Link to="/agent/pickup" className="btn btn-primary"><i className="ti ti-scan" /> Customer pickup</Link>
      </>} />
      <div className="grid-2" style={{ marginBottom: 20 }}>
        <div className="card">
          <CardHead title="Shelf capacity" description="Parcels physically at your point right now." />
          <div className="card-body">
            {point ? <>
              <div style={{ display: 'flex', alignItems: 'baseline', gap: 6, marginBottom: 12 }}>
                <span className="kpi-value">{point.currentLoad}</span><span className="faint">/ {point.maxCapacity} parcels</span>
              </div>
              <CapacityBar used={point.currentLoad} max={point.maxCapacity} />
              {!isFull(point) && point.currentLoad / point.maxCapacity >= 0.8 && (
                <div className="alert alert-warn" style={{ marginTop: 16, marginBottom: 0 }}><i className="ti ti-alert-triangle" />
                  <div>You're close to full. New shipments to your point are blocked once you reach capacity.</div></div>
              )}
            </> : <div className="skel" style={{ height: 60 }} />}
          </div>
        </div>
        <div className="card">
          <CardHead title="At the counter" />
          <div style={{ padding: 8 }}>
            {[
              ['/agent/dropoff', 'package-import', 'Receive a drop-off', 'Scan the sender’s QR label'],
              ['/agent/receive', 'truck-delivery', 'Receive from a driver', 'Scan and shelve delivered parcels'],
              ['/agent/pickup', 'hand-grab', 'Hand over a parcel', 'Scan, then check the pickup code'],
            ].map(([to, icon, t, d]) => (
              <Link key={to} to={to} className="notif" style={{ textDecoration: 'none', borderBottom: 0, borderRadius: 10 }}>
                <span className="ni"><i className={`ti ti-${icon}`} /></span>
                <div className="nb" style={{ color: 'var(--text)', fontWeight: 500 }}>{t}<div className="faint" style={{ fontSize: 12.5, fontWeight: 400 }}>{d}</div></div>
                <i className="ti ti-chevron-right faint" style={{ alignSelf: 'center' }} />
              </Link>
            ))}
          </div>
        </div>
      </div>
      <AgentParcelList />
    </>
  )
}

export function AgentParcels() {
  return (
    <>
      <PageHeader title="Parcels" description="Everything on your shelf, on its way to you, or waiting to go back." />
      <AgentParcelList />
    </>
  )
}

type CounterMode = 'dropoff' | 'receive' | 'pickup'

const COUNTER: Record<CounterMode, { icon: string; title: string; text: string; cta: string; endpoint: string; action: ScanResult['nextAction']; done: string }> = {
  dropoff: { icon: 'package-import', title: 'Scan the sender’s parcel', text: 'Scan the QR code on the label with the camera or a scanner, or type the tracking number.', cta: 'Confirm drop-off', endpoint: '/agent/receive-dropoff', action: 'ReceiveDropoff', done: 'Drop-off received' },
  receive: { icon: 'truck-delivery', title: 'Shelve a delivered parcel', text: 'Scan each parcel the driver hands over. It becomes ready for pickup and the recipient is notified.', cta: 'Shelve parcel', endpoint: '/agent/receive-from-driver', action: 'ReceiveFromDriver', done: 'Parcel shelved' },
  pickup: { icon: 'hand-grab', title: 'Verify and hand over', text: 'Scan the parcel, enter the recipient’s pickup code, and note who collected it.', cta: 'Confirm pickup', endpoint: '/agent/confirm-pickup', action: 'ConfirmPickup', done: 'Handed over' },
}
const MODE_FOR: Partial<Record<ScanResult['nextAction'], [string, string]>> = {
  ReceiveDropoff: ['/agent/dropoff', 'Receive drop-off'],
  ReceiveFromDriver: ['/agent/receive', 'Receive from driver'],
  ConfirmPickup: ['/agent/pickup', 'Customer pickup'],
}

function ScanConsole({ mode }: { mode: CounterMode }) {
  const [params] = useSearchParams()
  const [code, setCode] = useState(params.get('code') ?? '')
  const [pin, setPin] = useState('')
  const [collector, setCollector] = useState('')
  const [preview, setPreview] = useState<ScanResult | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [log, setLog] = useState<{ parcel: ParcelSummary; at: Date }[]>([])
  const toast = useToast()
  const copy = COUNTER[mode]
  const last = log[0]
  // A drop-off adds a parcel to the shelf, so it's blocked while the point is full (the server enforces this too).
  const { point, reload: reloadPoint } = useMyPoint()
  const blocked = mode === 'dropoff' && isFull(point)

  // Look the parcel up as soon as a code is scanned so the agent sees what it is before confirming.
  const lookup = async (value: string) => {
    if (!value.trim()) return
    try {
      const r = await api<ScanResult>('/agent/scan', { body: { code: value.trim() } })
      setPreview(r)
      if (mode === 'pickup' && !collector) setCollector(r.parcel.recipientName)
      setError(null)
    } catch (e) {
      setPreview(null)
      setError((e as Error).message)
    }
  }
  useEffect(() => { if (params.get('code')) lookup(params.get('code')!) /* eslint-disable-next-line react-hooks/exhaustive-deps */ }, [])

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!code.trim()) { setError('Scan or type a tracking number.'); return }
    if (mode === 'pickup' && !/^\d{6}$/.test(pin)) { setError('Enter the 6-digit pickup code from the recipient.'); return }
    if (mode === 'pickup' && collector.trim().length < 2) { setError('Enter the name of the person collecting the parcel.'); return }
    setBusy(true)
    setError(null)
    try {
      const body = mode === 'pickup' ? { code: code.trim(), pin, recipientName: collector.trim() } : { code: code.trim() }
      const res = await api<ParcelSummary>(copy.endpoint, { body })
      setLog((l) => [{ parcel: res, at: new Date() }, ...l].slice(0, 8))
      toast.success(copy.done, res.trackingNumber)
      setCode('')
      setPin('')
      setCollector('')
      setPreview(null)
      refreshDashboard()
      reloadPoint()
    } catch (err) {
      setError((err as Error).message)
    } finally {
      setBusy(false)
    }
  }

  const elsewhere = preview && preview.nextAction !== copy.action && MODE_FOR[preview.nextAction]

  return (
    <div className="grid-main">
      <div className="card scan" style={{ maxWidth: 'none' }}>
        <div className="scan-hero">
          <span className="scan-icon"><i className={`ti ti-${copy.icon}`} /></span>
          <div><h2>{copy.title}</h2><p>{copy.text}</p></div>
        </div>
        <form className="card-body" onSubmit={submit} style={{ padding: 24 }}>
          {last && !error && !preview && (
            <div className="result" role="status">
              <span className="ri"><i className="ti ti-check" /></span>
              <div>
                <b>{copy.done} · <span className="mono">{last.parcel.trackingNumber}</span></b>
                <p>{mode === 'dropoff' ? `From ${last.parcel.senderName}, going to ${last.parcel.pickupPoint}. Keep it aside for the driver.`
                  : mode === 'receive' ? `For ${last.parcel.recipientName}. They've been sent their pickup code.`
                  : `Collected. The sender has been notified and the proof of pickup is recorded.`}</p>
              </div>
            </div>
          )}
          {mode === 'dropoff' && <FullShelfAlert point={point} />}
          <ErrorBox message={error} />
          <div className="field">
            <label htmlFor="code">Tracking number or QR code <span className="req">*</span></label>
            <ScanInput value={code} autoFocus onChange={(v) => { setCode(v); setError(null); setPreview(null) }} onScanned={lookup} />
            <span className="help">A USB barcode scanner types straight into this field. <button type="button" className="link-btn" onClick={() => lookup(code)}>Look it up</button></span>
          </div>
          {preview && (
            <div className={`alert ${elsewhere || preview.nextAction === 'None' ? 'alert-warn' : 'alert-info'}`}>
              <i className={`ti ti-${elsewhere || preview.nextAction === 'None' ? 'alert-triangle' : 'package'}`} />
              <div>
                <b className="mono">{preview.parcel.trackingNumber}</b> · <StatusPill status={preview.parcel.status} />
                <div style={{ marginTop: 4 }}>{preview.parcel.senderName} → {preview.parcel.recipientName} · {preview.parcel.parcelSize}, {preview.parcel.weightKg} kg</div>
                <div style={{ marginTop: 4 }}>{preview.message}</div>
                {elsewhere && <Link to={`${elsewhere[0]}?code=${preview.parcel.trackingNumber}`} className="btn btn-sm" style={{ marginTop: 8 }}>Go to {elsewhere[1]}</Link>}
              </div>
            </div>
          )}
          {mode === 'pickup' && (
            <div className="form-grid">
              <div className="field pin-input">
                <label htmlFor="pin">Pickup code <span className="req">*</span></label>
                <input id="pin" className="input mono" inputMode="numeric" autoComplete="off" maxLength={6} placeholder="••••••" value={pin}
                  onChange={(e) => { setPin(e.target.value.replace(/\D/g, '')); setError(null) }} />
                <span className="help">The 6-digit code the recipient received.</span>
              </div>
              <div className="field">
                <label htmlFor="collector">Collected by <span className="req">*</span></label>
                <input id="collector" autoComplete="off" value={collector} onChange={(e) => setCollector(e.target.value)} placeholder="Full name" />
                <span className="help">Check their ID if someone collects on the recipient's behalf.</span>
              </div>
            </div>
          )}
          <button className="btn btn-primary btn-lg btn-block" disabled={busy || blocked}>
            {busy ? <><Spinner /> Checking…</> : blocked ? <><i className="ti ti-box-off" /> Your point is full</> : <><i className="ti ti-check" /> {copy.cta}</>}
          </button>
        </form>
      </div>
      <div className="card" style={{ alignSelf: 'start' }}>
        <CardHead title="This session" description="Parcels you processed on this screen." />
        {log.length === 0 ? <EmptyState icon="history" title="Nothing scanned yet" /> : (
          <div>
            {log.map(({ parcel, at }) => (
              <div className="notif" key={`${parcel.parcelId}-${at.getTime()}`}>
                <span className="ni" style={{ background: 'var(--ok-bg)', color: 'var(--ok)' }}><i className="ti ti-check" /></span>
                <div className="nb"><b className="mono" style={{ color: 'var(--text)' }}>{parcel.trackingNumber}</b>
                  <div className="faint" style={{ fontSize: 12.5 }}>{mode === 'dropoff' ? parcel.senderName : parcel.recipientName}</div></div>
                <time>{at.toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' })}</time>
              </div>
            ))}
          </div>
        )}
      </div>
    </div>
  )
}

export function AgentDropoff() {
  return (
    <>
      <PageHeader title="Receive a drop-off" description="A sender hands in a booked parcel at your counter." />
      <ScanConsole mode="dropoff" />
    </>
  )
}

export function AgentReceive() {
  return (
    <>
      <PageHeader title="Receive from driver" description="Shelve parcels a driver delivered. The pickup deadline starts now." />
      <ScanConsole mode="receive" />
    </>
  )
}

export function AgentPickup() {
  return (
    <>
      <PageHeader title="Customer pickup" description="Check the recipient’s pickup code before handing a parcel over." />
      <ScanConsole mode="pickup" />
    </>
  )
}

export function AgentReport() {
  const [params] = useSearchParams()
  return (
    <>
      <PageHeader title="Report a problem" description="Damaged, lost, or sent to the wrong point? Tell the operations team." />
      <div className="card card-pad" style={{ maxWidth: 760 }}><ReportProblemForm initialCode={params.get('code') ?? ''} /></div>
    </>
  )
}

// ===================== Driver =====================

const TASK_STYLE: Record<string, [string, string, string]> = {
  Collection: ['package-export', 'navy', 'Collection'],
  HubTransfer: ['arrows-exchange', 'violet', 'Hub transfer'],
  Delivery: ['truck-delivery', 'orange', 'Delivery'],
  Return: ['arrow-back-up', 'warn', 'Return'],
}

function TaskBadge({ type }: { type: string }) {
  const [icon, tone, label] = TASK_STYLE[type] ?? ['point', 'gray', type]
  return <span className={`badge ${tone}`}><i className={`ti ti-${icon}`} />{label}</span>
}

function Route({ from, to }: { from: string; to: string }) {
  return (
    <div className="job-route">
      <span className="pt" /><div><small>From</small>{from}</div>
      <span className="line" /><span />
      <span className="pt to" /><div><small>To</small>{to}</div>
    </div>
  )
}

/** Hand-over dialog: the driver records the parcel's condition and any notes. */
function CompleteDialog({ task, onClose, onDone }: { task: Transfer; onClose: () => void; onDone: () => void }) {
  const [condition, setCondition] = useState<'Good' | 'Damaged'>('Good')
  const [notes, setNotes] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const toast = useToast()

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (condition === 'Damaged' && notes.trim().length < 5) { setError('Describe the damage.'); return }
    setBusy(true)
    try {
      await api(`/transfers/${task.transferId}/complete`, { body: { condition, notes: notes.trim() } })
      toast.success(condition === 'Damaged' ? 'Damage reported' : 'Job completed', task.trackingNumber)
      onDone()
    } catch (err) {
      setError((err as Error).message)
      setBusy(false)
    }
  }

  return (
    <div className="overlay" onClick={onClose}>
      <form className="dialog" role="dialog" aria-modal="true" aria-labelledby="done-title" onClick={(e) => e.stopPropagation()} onSubmit={submit}>
        <div className="dialog-icon"><i className="ti ti-circle-check" /></div>
        <h2 id="done-title">{task.taskType === 'Delivery' ? 'Confirm delivery' : 'Confirm hand-over'}</h2>
        <div className="dialog-msg">Parcel <b className="mono">{task.trackingNumber}</b> handed over at <b>{task.to}</b>.</div>
        <ErrorBox message={error} />
        <div className="field">
          <label>Parcel condition</label>
          <div className="seg" role="radiogroup" aria-label="Parcel condition">
            {(['Good', 'Damaged'] as const).map((c) => (
              <label key={c} className={`seg-opt ${condition === c ? 'on' : ''} ${c === 'Damaged' ? 'bad' : ''}`}>
                <input type="radio" name="cond" checked={condition === c} onChange={() => setCondition(c)} />
                <i className={`ti ti-${c === 'Good' ? 'circle-check' : 'package-off'}`} /> {c}
              </label>
            ))}
          </div>
          {condition === 'Damaged' && <span className="help">The parcel is held and the operations team is alerted.</span>}
        </div>
        <div className="field">
          <label htmlFor="done-notes">Notes {condition === 'Damaged' && <span className="req">*</span>}</label>
          <textarea id="done-notes" rows={2} value={notes} onChange={(e) => setNotes(e.target.value)} placeholder="Left with the shop owner…" />
        </div>
        <div className="dialog-actions">
          <button type="button" className="btn" onClick={onClose}>Cancel</button>
          <button className={`btn ${condition === 'Damaged' ? 'btn-danger-solid' : 'btn-primary'}`} disabled={busy}>{busy && <Spinner />} Confirm</button>
        </div>
      </form>
    </div>
  )
}

export function DriverHome() {
  const { data, reload } = useApi<Transfer[]>('/transfers')
  const [busyId, setBusyId] = useState<number | null>(null)
  const [completing, setCompleting] = useState<Transfer | null>(null)
  const [reporting, setReporting] = useState<Transfer | null>(null)
  const confirm = useConfirm()
  const toast = useToast()
  const jobs = useMemo(() => [...(data ?? [])].sort((a, b) =>
    (a.taskStatus === 'InProgress' ? 0 : 1) - (b.taskStatus === 'InProgress' ? 0 : 1) ||
    new Date(a.scheduledAt).getTime() - new Date(b.scheduledAt).getTime()), [data])

  const act = async (t: Transfer, action: 'start' | 'fail') => {
    let body: unknown
    if (action === 'fail') {
      const reason = await confirm({
        title: `Report a failed ${TASK_STYLE[t.taskType]?.[2].toLowerCase() ?? 'job'}`, danger: true, confirmLabel: 'Report failure', icon: 'alert-triangle',
        message: t.taskType === 'Delivery' ? 'The parcel goes back to the sorting hub so it can be reassigned.' : 'The task will be closed as failed and the operations team alerted.',
        input: { label: 'What happened?', placeholder: 'Shop closed, address not found…' },
      })
      if (reason === null) return
      body = { reason }
    }
    setBusyId(t.transferId)
    try {
      await api(`/transfers/${t.transferId}/${action}`, body ? { body } : { method: 'POST' })
      toast.success(action === 'start' ? 'Job started' : 'Failure reported', t.trackingNumber)
      reload()
      refreshDashboard()
    } catch (e) {
      toast.error('Couldn’t update the job', (e as Error).message)
    } finally {
      setBusyId(null)
    }
  }

  return (
    <>
      <DashboardHeader highlight={0} action={<Link to="/driver/history" className="btn"><i className="ti ti-history" /> Job history</Link>} />
      <div className="card-head" style={{ padding: '0 0 14px', border: 0 }}>
        <div><h2 style={{ fontSize: 16 }}>Assigned jobs</h2><p>Jobs in progress come first, then by scheduled time.</p></div>
      </div>
      {!data ? <div className="card"><SkeletonRows rows={3} cols={3} /></div> : jobs.length === 0 ? (
        <div className="card"><EmptyState icon="mood-smile" title="No jobs right now" text="Your sorting hub will assign collections and deliveries here." /></div>
      ) : (
        <div className="jobs">
          {jobs.map((t) => {
            const active = t.taskStatus === 'InProgress'
            const busy = busyId === t.transferId
            return (
              <article key={t.transferId} className={`job ${active ? 'active' : ''}`}>
                <div>
                  <div className="job-meta">
                    <TaskBadge type={t.taskType} />
                    <span className="mono strong">{t.trackingNumber}</span>
                    <StatusPill status={t.taskStatus} />
                    <span className="faint" style={{ fontSize: 12.5 }}><i className="ti ti-calendar" /> {formatDate(t.scheduledAt, true)}</span>
                    {t.pickedUpAt && <span className="faint" style={{ fontSize: 12.5 }}><i className="ti ti-package-export" /> Picked up {formatDate(t.pickedUpAt, true)}</span>}
                  </div>
                  <Route from={t.from} to={t.to} />
                </div>
                <div className="job-actions">
                  {active ? <>
                    <button className="btn btn-primary" disabled={busy} onClick={() => setCompleting(t)}>
                      <i className="ti ti-check" /> {t.taskType === 'Delivery' ? 'Delivered' : 'Handed over'}
                    </button>
                    <button className="btn btn-danger" disabled={busy} onClick={() => act(t, 'fail')}><i className="ti ti-alert-triangle" /> Failed</button>
                  </> : (
                    <button className="btn btn-dark" disabled={busy} onClick={() => act(t, 'start')}>
                      {busy ? <Spinner /> : <i className="ti ti-player-play" />} Picked up, start
                    </button>
                  )}
                  <button className="btn btn-ghost btn-sm" onClick={() => setReporting(t)}><i className="ti ti-flag" /> Report problem</button>
                </div>
              </article>
            )
          })}
        </div>
      )}
      {completing && <CompleteDialog task={completing} onClose={() => setCompleting(null)} onDone={() => { setCompleting(null); reload(); refreshDashboard() }} />}
      {reporting && (
        <div className="overlay" onClick={() => setReporting(null)}>
          <div className="dialog" style={{ width: 560 }} role="dialog" aria-modal="true" aria-label="Report a problem" onClick={(e) => e.stopPropagation()}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 12 }}>
              <h2>Report a problem</h2>
              <button className="btn btn-ghost btn-icon" onClick={() => setReporting(null)} aria-label="Close"><i className="ti ti-x" /></button>
            </div>
            <ReportProblemForm initialCode={reporting.trackingNumber} types={['Damaged', 'Lost', 'DriverDelay', 'PickupPointFull', 'WrongPickupPoint']}
              onDone={() => { setReporting(null); reload() }} />
          </div>
        </div>
      )}
    </>
  )
}

function TransferTable({ rows, actions, toolbar }: { rows: Transfer[] | null; actions?: (t: Transfer) => ReactNode; toolbar?: ReactNode }) {
  const [q, setQ] = useState('')
  const filtered = useMemo(() => {
    const s = q.trim().toLowerCase()
    return rows?.filter((t) => !s || [t.trackingNumber, t.driverName, t.from, t.to, t.taskType].some((v) => v.toLowerCase().includes(s))) ?? null
  }, [rows, q])
  const pg = usePagination(filtered, 10)
  return (
    <>
      <div className="table-toolbar">
        <SearchInput value={q} onChange={setQ} placeholder="Search parcel, driver, place…" />
        <div className="grow" />
        {toolbar}
      </div>
      {!filtered ? <SkeletonRows /> : filtered.length === 0 ? <EmptyState icon="route-off" title={q ? 'No matches' : 'No jobs to show'} /> : (
        <div className="table-wrap">
          <table className="table">
            <thead><tr><th>Parcel</th><th>Job</th><th>Route</th><th className="col-opt">Driver</th><th className="col-opt">Times</th><th>Status</th>{actions && <th />}</tr></thead>
            <tbody>
              {pg.pageItems!.map((t) => (
                <tr key={t.transferId}>
                  <td className="strong mono nowrap">{t.trackingNumber}</td>
                  <td><TaskBadge type={t.taskType} /></td>
                  <td className="muted" style={{ minWidth: 220 }}>{t.from}<span className="sub"><i className="ti ti-arrow-down-right" /> {t.to}</span>
                    {t.notes && <span className="sub"><i className="ti ti-note" /> {t.notes}</span>}</td>
                  <td className="muted nowrap col-opt">{t.driverName}</td>
                  <td className="muted nowrap col-opt" style={{ fontSize: 13 }}>
                    <div>Planned {formatDate(t.scheduledAt, true)}</div>
                    {t.pickedUpAt && <div className="sub">Picked up {formatDate(t.pickedUpAt, true)}</div>}
                    {t.deliveredAt && <div className="sub">Handed over {formatDate(t.deliveredAt, true)}</div>}
                  </td>
                  <td><StatusPill status={t.taskStatus} />{t.condition === 'Damaged' && <div style={{ marginTop: 4 }}><StatusPill status="Damaged" /></div>}</td>
                  {actions && <td>{actions(t)}</td>}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      <Pager {...pg} />
    </>
  )
}

export function DriverHistory() {
  const { data } = useApi<Transfer[]>('/transfers?openOnly=false')
  const [status, setStatus] = useState('')
  const rows = status ? data?.filter((t) => t.taskStatus === status) ?? null : data
  return (
    <>
      <PageHeader title="Job history" description="Every job assigned to you, including completed and failed ones." />
      <div className="card">
        <TransferTable rows={rows} toolbar={
          <select className="input" style={{ width: 170, height: 36 }} value={status} onChange={(e) => setStatus(e.target.value)} aria-label="Filter by status">
            <option value="">All statuses</option>
            {['Scheduled', 'InProgress', 'Completed', 'Failed'].map((s) => <option key={s} value={s}>{statusLabel(s)}</option>)}
          </select>
        } />
      </div>
    </>
  )
}

// ===================== Sorting center / dispatch =====================

type TaskKind = 'Collection' | 'Delivery' | 'HubTransfer' | 'Return'
const defaultTask = (p: ParcelSummary): TaskKind =>
  p.status === 'DroppedOff' ? 'Collection' : p.status === 'ReturnToSenderInitiated' ? 'Return' : 'Delivery'

/** Dispatch queue. Sorting hubs assign their own drivers; operations managers can assign any driver in the network. */
export function DispatchQueue({ network = false }: { network?: boolean }) {
  const { user } = useAuth()
  const { data: queue, reload } = useApi<ParcelSummary[]>('/transfers/queue')
  const { data: drivers } = useApi<Driver[]>('/transfers/drivers')
  const { data: hubs } = useApi<SortingCenter[]>('/sorting-centers')
  const [driverFor, setDriverFor] = useState<Record<number, string>>({})
  const [taskFor, setTaskFor] = useState<Record<number, TaskKind>>({})
  const [hubFor, setHubFor] = useState<Record<number, string>>({})
  const [kind, setKind] = useState<'all' | 'Collection' | 'Delivery' | 'Return'>('all')
  const [busyId, setBusyId] = useState<number | null>(null)
  const toast = useToast()

  const task = (p: ParcelSummary) => taskFor[p.parcelId] ?? defaultTask(p)
  const counts = useMemo(() => {
    const c = { all: queue?.length ?? 0, Collection: 0, Delivery: 0, Return: 0 }
    queue?.forEach((p) => { c[defaultTask(p) as 'Collection' | 'Delivery' | 'Return']++ })
    return c
  }, [queue])
  const shown = kind === 'all' ? queue : queue?.filter((p) => defaultTask(p) === kind) ?? null
  const otherHubs = (hubs ?? []).filter((h) => network || h.sortingCenterId !== user?.id)

  const assign = async (p: ParcelSummary) => {
    const driverId = Number(driverFor[p.parcelId] ?? drivers?.[0]?.driverId)
    if (!driverId) { toast.error('No driver available', 'Drivers sign up and choose a hub, then an admin approves them.'); return }
    const t = task(p)
    const toHub = t === 'HubTransfer' ? Number(hubFor[p.parcelId] ?? otherHubs[0]?.sortingCenterId) : null
    if (t === 'HubTransfer' && !toHub) { toast.error('No other hub', 'Add another sorting hub before planning hub transfers.'); return }
    setBusyId(p.parcelId)
    try {
      await api('/transfers', { body: { parcelId: p.parcelId, driverId, taskType: t, toSortingCenterId: toHub } })
      const name = drivers?.find((d) => d.driverId === driverId)?.fullName
      toast.success(`${TASK_STYLE[t]![2]} assigned`, `${p.trackingNumber} → ${name}`)
      reload()
      refreshDashboard()
    } catch (e) {
      toast.error('Couldn’t assign the job', (e as Error).message)
    } finally {
      setBusyId(null)
    }
  }

  return (
    <>
      {drivers && drivers.length === 0 && <Alert tone="warn">{network ? 'There are no approved drivers yet.' : "Your hub has no approved drivers yet, so jobs can't be assigned."}</Alert>}
      <div className="card">
        <CardHead title="Dispatch queue" description="Collection: drop-off point → hub · Delivery: hub → pickup point · Hub transfer: hub → hub · Return: back to the sender." />
        <div className="tabs" role="tablist">
          {(['all', 'Collection', 'Delivery', 'Return'] as const).map((k) => (
            <button key={k} role="tab" aria-selected={kind === k} className={`tab ${kind === k ? 'on' : ''}`} onClick={() => setKind(k)}>
              {k === 'all' ? 'All' : k} <span className="count">{counts[k]}</span>
            </button>
          ))}
        </div>
        <ParcelTable parcels={shown} empty="Nothing to dispatch. Every parcel has a job." emptyIcon="checks" columns={['route', 'status']}
          actions={(p) => (
            <>
              {p.status === 'AtSortingHub' ? (
                <select className="input" style={{ height: 32, width: 130, fontSize: 13 }} aria-label={`Job for ${p.trackingNumber}`}
                  value={task(p)} onChange={(e) => setTaskFor((d) => ({ ...d, [p.parcelId]: e.target.value as TaskKind }))}>
                  <option value="Delivery">Delivery</option>
                  <option value="HubTransfer">Hub transfer</option>
                </select>
              ) : <TaskBadge type={task(p)} />}
              {task(p) === 'HubTransfer' && (
                <select className="input" style={{ height: 32, width: 150, fontSize: 13 }} aria-label="Destination hub"
                  value={hubFor[p.parcelId] ?? ''} onChange={(e) => setHubFor((d) => ({ ...d, [p.parcelId]: e.target.value }))}>
                  {otherHubs.map((h) => <option key={h.sortingCenterId} value={h.sortingCenterId}>{h.centerName}</option>)}
                </select>
              )}
              <select className="input" style={{ height: 32, width: 170, fontSize: 13 }} aria-label={`Driver for ${p.trackingNumber}`}
                value={driverFor[p.parcelId] ?? ''} onChange={(e) => setDriverFor((d) => ({ ...d, [p.parcelId]: e.target.value }))}>
                {(drivers ?? []).map((d) => <option key={d.driverId} value={d.driverId}>{d.fullName}{network ? ` · ${d.hubName}` : ''}</option>)}
              </select>
              <button className="btn btn-primary btn-sm" disabled={busyId === p.parcelId || !drivers?.length} onClick={() => assign(p)}>
                {busyId === p.parcelId ? <Spinner /> : <i className="ti ti-send" />} Assign
              </button>
            </>
          )} />
      </div>
    </>
  )
}

export function SortingHome() {
  return (
    <>
      <DashboardHeader highlight={0} action={<Link to="/sorting/tasks" className="btn"><i className="ti ti-arrows-exchange" /> All transfers</Link>} />
      <DispatchQueue />
    </>
  )
}

export function TransfersPage({ title = 'Transfers', description = 'Jobs your hub has assigned to its drivers.' }: { title?: string; description?: string }) {
  const [open, setOpen] = useState(true)
  const { data } = useApi<Transfer[]>(`/transfers?openOnly=${open}`)
  return (
    <>
      <PageHeader title={title} description={description} />
      <div className="card">
        <div className="tabs" role="tablist">
          <button role="tab" aria-selected={open} className={`tab ${open ? 'on' : ''}`} onClick={() => setOpen(true)}>Open {open && data && <span className="count">{data.length}</span>}</button>
          <button role="tab" aria-selected={!open} className={`tab ${!open ? 'on' : ''}`} onClick={() => setOpen(false)}>All {!open && data && <span className="count">{data.length}</span>}</button>
        </div>
        <TransferTable rows={data} />
      </div>
    </>
  )
}

export const SortingTasks = () => <TransfersPage />
