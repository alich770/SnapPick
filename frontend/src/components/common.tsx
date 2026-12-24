import { useCallback, useEffect, useMemo, useState, type ReactNode } from 'react'
import { useNavigate } from 'react-router-dom'
import { api } from '../api'
import type { ParcelSummary } from '../types'
import { Alert, EmptyState, Pager, SearchInput, SkeletonRows, usePagination } from './ui'

// Loads data from the API and exposes loading/error state plus a reload function.
export function useApi<T>(path: string | null) {
  const [data, setData] = useState<T | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [loading, setLoading] = useState(!!path)

  const reload = useCallback(async () => {
    if (!path) return
    setLoading(true)
    try {
      setData(await api<T>(path))
      setError(null)
    } catch (e) {
      setError((e as Error).message)
    } finally {
      setLoading(false)
    }
  }, [path])

  useEffect(() => {
    reload()
  }, [reload])

  return { data, error, loading, reload, setData }
}

// ---------------------------------------------------------------------------
// Status vocabulary: one tone, label, and icon per parcel / task / payment state
// ---------------------------------------------------------------------------

type Tone = 'ok' | 'info' | 'warn' | 'bad' | 'gray' | 'violet' | 'navy' | 'orange'

const STATUS: Record<string, [Tone, string, string]> = {
  Created: ['gray', 'Booked', 'file-plus'],
  LabelGenerated: ['gray', 'Label ready', 'qrcode'],
  DroppedOff: ['navy', 'Dropped off', 'package-import'],
  CollectedByDriver: ['violet', 'Collected by driver', 'truck'],
  InTransit: ['violet', 'In transit', 'truck'],
  AtSortingHub: ['violet', 'At sorting hub', 'building-warehouse'],
  OutForDelivery: ['info', 'Out for delivery', 'truck-delivery'],
  ArrivedAtPickupPoint: ['info', 'Arrived at point', 'building-store'],
  ReadyForPickup: ['orange', 'Ready for pickup', 'package'],
  PickedUp: ['ok', 'Picked up', 'circle-check'],
  PickupExpired: ['bad', 'Pickup expired', 'clock-x'],
  ReturnToSenderInitiated: ['warn', 'Return started', 'arrow-back-up'],
  ReturnedToSender: ['warn', 'Returned to sender', 'arrow-back-up'],
  Cancelled: ['gray', 'Cancelled', 'ban'],
  Damaged: ['bad', 'Damaged', 'package-off'],
  Lost: ['bad', 'Lost', 'help-hexagon'],
  Open: ['bad', 'Open', 'alert-circle'],
  Resolved: ['ok', 'Resolved', 'circle-check'],
  Good: ['ok', 'Good', 'circle-check'],
  Scheduled: ['gray', 'Scheduled', 'calendar'],
  InProgress: ['info', 'In progress', 'progress'],
  Completed: ['ok', 'Completed', 'circle-check'],
  Failed: ['bad', 'Failed', 'alert-triangle'],
  Pending: ['warn', 'Pending', 'clock'],
  Paid: ['ok', 'Paid', 'circle-check'],
  Refunded: ['gray', 'Refunded', 'receipt-refund'],
  Requested: ['warn', 'Requested', 'clock'],
  Returned: ['ok', 'Returned', 'circle-check'],
}

// Problem types drivers, agents and hubs can report (section 3.13).
export const EXCEPTION_TYPES: [string, string, string][] = [
  ['Damaged', 'Damaged', 'package-off'],
  ['Lost', 'Lost', 'help-hexagon'],
  ['WrongPickupPoint', 'Wrong pickup point', 'map-pin-x'],
  ['PickupPointFull', 'Pickup point full', 'box-off'],
  ['DriverDelay', 'Driver delay', 'clock-pause'],
  ['RecipientDidNotCollect', 'Recipient did not collect', 'user-x'],
]
export const exceptionLabel = (t: string) => EXCEPTION_TYPES.find(([v]) => v === t)?.[1] ?? t

export const statusLabel = (s: string) => STATUS[s]?.[1] ?? s
export const statusIcon = (s: string) => STATUS[s]?.[2] ?? 'point'

export function StatusPill({ status }: { status: string }) {
  const [tone, label] = STATUS[status] ?? ['gray', status]
  return <span className={`badge ${tone}`}><span className="dot" />{label}</span>
}

export function Badge({ tone = 'gray', children, icon }: { tone?: Tone; children: ReactNode; icon?: string }) {
  return <span className={`badge ${tone}`}>{icon && <i className={`ti ti-${icon}`} />}{children}</span>
}

// ---------------------------------------------------------------------------
// Formatting
// ---------------------------------------------------------------------------

export const formatDate = (iso: string | null | undefined, withTime = false) =>
  iso
    ? new Date(iso).toLocaleString('en-GB', {
        day: '2-digit', month: 'short', year: 'numeric',
        ...(withTime ? { hour: '2-digit', minute: '2-digit' } : {}),
      })
    : '—'

export const timeAgo = (iso: string) => {
  const s = Math.max(0, (Date.now() - new Date(iso).getTime()) / 1000)
  if (s < 60) return 'Just now'
  if (s < 3600) return `${Math.floor(s / 60)} min ago`
  if (s < 86400) return `${Math.floor(s / 3600)} h ago`
  if (s < 7 * 86400) return `${Math.floor(s / 86400)} d ago`
  return formatDate(iso)
}

export const money = (n: number) => `$${n.toFixed(2)}`

export const SERVICE_LABELS: Record<string, string> = { Standard: 'Standard', Express: 'Express', Economy: 'Economy', ReturnShipment: 'Return' }
export const serviceLabel = (s: string) => SERVICE_LABELS[s] ?? s

export const initials = (name: string) =>
  name.split(/\s+/).filter(Boolean).slice(0, 2).map((w) => w[0]!.toUpperCase()).join('') || '?'

export function Deadline({ iso }: { iso: string | null }) {
  if (!iso) return <span className="faint">—</span>
  const days = (new Date(iso).getTime() - Date.now()) / 86400000
  const cls = days < 0 ? 'late' : days < 2 ? 'soon' : ''
  const text = days < 0 ? 'Overdue' : days < 1 ? 'Today' : days < 2 ? 'Tomorrow' : formatDate(iso)
  return <span className={`deadline ${cls}`} title={formatDate(iso, true)}>{cls && <i className="ti ti-clock" />}{text}</span>
}

export function CapacityBar({ used, max, label = true }: { used: number; max: number; label?: boolean }) {
  const pct = max > 0 ? Math.min(100, Math.round((used / max) * 100)) : 0
  const cls = pct >= 95 ? 'full' : pct >= 80 ? 'warn' : ''
  return (
    <div className="capacity">
      <div className={`capacity-bar ${cls}`} role="progressbar" aria-valuenow={pct} aria-valuemin={0} aria-valuemax={100}>
        <div style={{ width: `${pct}%` }} />
      </div>
      {label && (
        <div className="capacity-meta">
          <span>{used} / {max} parcels</span>
          <span style={cls ? { color: cls === 'full' ? 'var(--bad)' : 'var(--warn)', fontWeight: 500 } : undefined}>
            {pct >= 95 ? 'Full' : pct >= 80 ? 'Almost full' : `${max - used} free`}
          </span>
        </div>
      )}
    </div>
  )
}

// ---------------------------------------------------------------------------
// Loading / error
// ---------------------------------------------------------------------------

export function Loading({ rows = 4 }: { rows?: number }) {
  return <SkeletonRows rows={rows} />
}

export function ErrorBox({ message }: { message: string | null }) {
  return message ? <Alert tone="error">{message}</Alert> : null
}

// ---------------------------------------------------------------------------
// Parcel table: search, sort, paginate
// ---------------------------------------------------------------------------

type Column = 'route' | 'recipient' | 'sender' | 'deadline' | 'status' | 'price'

export function ParcelTable({
  parcels, empty, linkBase, columns = ['route', 'status'], actions, toolbar, searchable = true, pageSize = 10, emptyIcon = 'package-off',
}: {
  parcels: ParcelSummary[] | null
  empty: string
  linkBase?: string
  columns?: Column[]
  actions?: (p: ParcelSummary) => ReactNode
  toolbar?: ReactNode
  searchable?: boolean
  pageSize?: number
  emptyIcon?: string
}) {
  const navigate = useNavigate()
  const [query, setQuery] = useState('')
  const [sortNewest, setSortNewest] = useState(true)

  const filtered = useMemo(() => {
    if (!parcels) return null
    const q = query.trim().toLowerCase()
    const list = q
      ? parcels.filter((p) => [p.trackingNumber, p.senderName, p.recipientName, p.dropoffPoint, p.pickupPoint, statusLabel(p.status)]
          .some((v) => v.toLowerCase().includes(q)))
      : parcels
    return [...list].sort((a, b) => (sortNewest ? 1 : -1) * (new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime()))
  }, [parcels, query, sortNewest])

  const pg = usePagination(filtered, pageSize)
  const has = (c: Column) => columns.includes(c)
  const showToolbar = (searchable && (parcels?.length ?? 0) > 0) || toolbar

  return (
    <>
      {showToolbar && (
        <div className="table-toolbar">
          {searchable && (parcels?.length ?? 0) > 0 && <SearchInput value={query} onChange={setQuery} placeholder="Search tracking, name, point…" />}
          <div className="grow" />
          {toolbar}
        </div>
      )}
      {!parcels ? <SkeletonRows /> : filtered!.length === 0 ? (
        query
          ? <EmptyState icon="search-off" title="No matches" text={`Nothing matches “${query}”. Try a tracking number or a name.`} />
          : <EmptyState icon={emptyIcon} title={empty} />
      ) : (
        <div className="table-wrap">
          <table className="table">
            <thead>
              <tr>
                <th>
                  <button className="th-sort" onClick={() => setSortNewest(!sortNewest)} aria-label="Sort by date">
                    Parcel <i className={`ti ti-arrow-${sortNewest ? 'down' : 'up'}`} />
                  </button>
                </th>
                {has('route') && <th className="col-opt">Route</th>}
                {has('sender') && <th className="col-opt">Sender</th>}
                {has('recipient') && <th className="col-opt">Recipient</th>}
                {has('deadline') && <th className="col-opt">Pickup by</th>}
                {has('price') && <th className="right col-opt">Price</th>}
                {has('status') && <th>Status</th>}
                {(actions || linkBase) && <th><span className="sr-only">Actions</span></th>}
              </tr>
            </thead>
            <tbody>
              {pg.pageItems!.map((p) => (
                <tr key={p.parcelId} className={linkBase ? 'clickable' : ''} onClick={() => linkBase && navigate(`${linkBase}/${p.parcelId}`)}>
                  <td className="nowrap">
                    <span className="strong mono">{p.trackingNumber}</span>
                    <span className="sub">{serviceLabel(p.serviceType)} · {p.parcelSize} · {p.weightKg} kg · {formatDate(p.createdAt)}</span>
                    <span className="sub only-sm">{p.dropoffPoint} → {p.pickupPoint}</span>
                  </td>
                  {has('route') && (
                    <td className="muted col-opt">
                      <span className="nowrap">{p.dropoffPoint}</span>
                      <span className="sub nowrap"><i className="ti ti-arrow-down-right" /> {p.pickupPoint}</span>
                    </td>
                  )}
                  {has('sender') && <td className="muted nowrap col-opt">{p.senderName}</td>}
                  {has('recipient') && <td className="muted nowrap col-opt">{p.recipientName}</td>}
                  {has('deadline') && <td className="nowrap col-opt"><Deadline iso={p.pickupDeadline} /></td>}
                  {has('price') && <td className="right nowrap col-opt" style={{ fontVariantNumeric: 'tabular-nums' }}>{money(p.price)}</td>}
                  {has('status') && <td><StatusPill status={p.status} /></td>}
                  {(actions || linkBase) && (
                    <td onClick={(e) => actions && e.stopPropagation()}>
                      <div className="row-actions">
                        {actions?.(p)}
                        {linkBase && !actions && <i className="ti ti-chevron-right faint" style={{ fontSize: 18 }} />}
                      </div>
                    </td>
                  )}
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

// ---------------------------------------------------------------------------
// Tracking: lifecycle progress + timeline
// ---------------------------------------------------------------------------

const STAGES: [string, string, string[]][] = [
  ['Booked', 'file-plus', ['Created', 'LabelGenerated']],
  ['Dropped off', 'package-import', ['DroppedOff']],
  ['In transit', 'truck', ['CollectedByDriver', 'InTransit', 'AtSortingHub', 'OutForDelivery', 'ArrivedAtPickupPoint']],
  ['Ready', 'package', ['ReadyForPickup']],
  ['Collected', 'circle-check', ['PickedUp']],
]

export const HALTED = ['PickupExpired', 'ReturnToSenderInitiated', 'ReturnedToSender', 'Cancelled', 'Damaged', 'Lost']

export function ParcelProgress({ status }: { status: string }) {
  const halted = HALTED.includes(status)
  const idx = STAGES.findIndex(([, , s]) => s.includes(status))
  // A halted parcel shows how far it got: returns happen after "Ready", cancellations right after booking, incidents in transit.
  const reached = idx >= 0 ? idx : status === 'Cancelled' ? 0 : status === 'Damaged' || status === 'Lost' ? 2 : 3
  return (
    <div className="progress" aria-label={`Status: ${statusLabel(status)}`}>
      {STAGES.map(([label, icon], i) => {
        const state = i < reached || (i === reached && status === 'PickedUp') ? 'done'
          : i === reached ? (halted ? 'halt' : 'current') : ''
        return (
          <div key={label} className={`progress-step ${state}`}>
            <span className="pdot"><i className={`ti ti-${state === 'done' ? 'check' : state === 'halt' ? 'x' : icon}`} /></span>
            <span className="ps-label">{label}</span>
          </div>
        )
      })}
    </div>
  )
}

export function Timeline({ history }: { history: { status: string; locationNote: string; at: string }[] }) {
  const items = [...history].reverse()
  const bad = ['PickupExpired', 'Cancelled', 'Damaged', 'Lost']
  return (
    <ol className="timeline">
      {items.map((h, i) => (
        <li key={i} className={`tl-item ${bad.includes(h.status) ? 'bad' : i === 0 ? 'current' : 'done'}`}>
          <span className="tl-dot"><i className={`ti ti-${statusIcon(h.status)}`} /></span>
          <div className="tl-body">
            <b>{statusLabel(h.status)}</b>
            <span>{h.locationNote}</span>
            <time dateTime={h.at}>{formatDate(h.at, true)}</time>
          </div>
        </li>
      ))}
    </ol>
  )
}
