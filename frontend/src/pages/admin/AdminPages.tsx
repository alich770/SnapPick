import { Fragment, useEffect, useMemo, useState, type FormEvent, type ReactNode } from 'react'
import { Link } from 'react-router-dom'
import { api } from '../../api'
import { useAuth } from '../../auth'
import { DashboardHeader, refreshDashboard } from '../../components/AppLayout'
import { CapacityBar, ErrorBox, exceptionLabel, formatDate, initials, money, ParcelTable, StatusPill, statusLabel, timeAgo, useApi } from '../../components/common'
import { LocationPicker } from '../../components/maps'
import {
  Alert, CardHead, Donut, EmptyState, HBarChart, PageHeader, Pager, SearchInput, SkeletonRows, Spinner, useConfirm, usePagination, useToast,
} from '../../components/ui'
import {
  ROLE_LABELS, type Account, type AuditLog, type ParcelExceptionItem, type ParcelSize, type ParcelSummary, type PickupPoint, type PricingRule,
  type PricingModelName, type Report, type ReportInfo, type ReturnItem, type Role, type Setting,
} from '../../types'

const ROLE_ICON: Record<Role, string> = {
  Client: 'user', Agent: 'building-store', Driver: 'truck', SortingCenter: 'building-warehouse', Admin: 'shield-lock', OperationsManager: 'steering-wheel',
}

/** Small modal shell used by the edit dialogs on these pages. */
function Modal({ title, icon, width = 560, onClose, onSubmit, children, footer }: {
  title: string; icon: string; width?: number; onClose: () => void; onSubmit: (e: FormEvent) => void; children: ReactNode; footer: ReactNode
}) {
  useEffect(() => {
    const esc = (e: KeyboardEvent) => e.key === 'Escape' && onClose()
    window.addEventListener('keydown', esc)
    return () => window.removeEventListener('keydown', esc)
  }, [onClose])
  return (
    <div className="overlay" onMouseDown={(e) => e.target === e.currentTarget && onClose()}>
      <form className="dialog" role="dialog" aria-modal="true" aria-labelledby="modal-title" onSubmit={onSubmit} style={{ width, maxHeight: 'calc(100vh - 32px)', overflowY: 'auto' }}>
        <div className="dialog-icon"><i className={`ti ti-${icon}`} /></div>
        <h2 id="modal-title">{title}</h2>
        <div style={{ height: 14 }} />
        {children}
        <div className="dialog-actions" style={{ marginTop: 12, paddingTop: 18, borderTop: '1px solid var(--border)' }}>{footer}</div>
      </form>
    </div>
  )
}

// Approve / block buttons shared by the dashboard and the users page.
function useAccountActions(onChange: () => void) {
  const confirm = useConfirm()
  const toast = useToast()
  return async (a: Account, action: 'approve' | 'block') => {
    if (action === 'block') {
      const ok = await confirm({
        title: `Block ${a.name}?`, danger: true, confirmLabel: 'Block account',
        message: 'They won’t be able to log in until an admin restores the account.',
      })
      if (ok === null) return
    }
    try {
      await api(`/admin/users/${a.role}/${a.id}/${action}`, { method: 'POST' })
      toast.success(action === 'approve' ? 'Account approved' : 'Account blocked', a.name)
      onChange()
      refreshDashboard()
    } catch (e) {
      toast.error('Couldn’t update the account', (e as Error).message)
    }
  }
}

// ===================== Admin dashboard =====================

export function AdminHome() {
  const { data: pending, reload } = useApi<Account[]>('/admin/pending')
  const { data: byStatus } = useApi<Report>('/operations/reports/parcels-by-status')
  const act = useAccountActions(reload)

  return (
    <>
      <DashboardHeader action={<Link to="/admin/reports" className="btn"><i className="ti ti-chart-bar" /> Reports</Link>} />
      <div className="grid-main">
        <div className="stack">
          <div className="card">
            <CardHead title="Parcels by status" description="Every parcel in the network right now." />
            <div className="card-body">
              {!byStatus ? <div className="skel" style={{ height: 150 }} /> : byStatus.rows.length === 0
                ? <EmptyState icon="packages" title="No parcels yet" />
                : <Donut data={byStatus.rows.map((r) => ({ label: r[0]!, value: Number(r[1]) }))} />}
            </div>
          </div>
          <CapacityCard link="/admin/pickup-points" />
        </div>
        <div className="card" style={{ alignSelf: 'start' }}>
          <CardHead title="Pending approvals" description="Accounts that can't log in until approved."
            actions={pending && pending.length > 0 && <span className="badge orange">{pending.length}</span>} />
          {!pending ? <SkeletonRows rows={3} cols={2} /> : pending.length === 0 ? (
            <EmptyState icon="user-check" title="All caught up" text="New partner sign-ups will appear here." />
          ) : (
            <div>
              {pending.slice(0, 6).map((a) => (
                <div className="notif" key={`${a.role}-${a.id}`} style={{ alignItems: 'center' }}>
                  <span className="ni"><i className={`ti ti-${ROLE_ICON[a.role]}`} /></span>
                  <div className="nb" style={{ color: 'var(--text)' }}>
                    <b style={{ fontWeight: 600 }}>{a.name}</b>
                    <div className="faint" style={{ fontSize: 12.5 }}>{ROLE_LABELS[a.role]} · {timeAgo(a.createdAt)}</div>
                  </div>
                  <div className="row-actions">
                    <button className="btn btn-sm btn-primary" onClick={() => act(a, 'approve')}>Approve</button>
                  </div>
                </div>
              ))}
              {pending.length > 6 && <div style={{ padding: 14, textAlign: 'center' }}><Link to="/admin/users">View all {pending.length}</Link></div>}
            </div>
          )}
        </div>
      </div>
    </>
  )
}

/** Busiest pickup points by load. */
function CapacityCard({ link }: { link: string }) {
  const { data } = useApi<PickupPoint[]>('/operations/pickup-points')
  const busiest = useMemo(() => [...(data ?? [])].sort((a, b) => b.currentLoad / b.maxCapacity - a.currentLoad / a.maxCapacity).slice(0, 5), [data])
  return (
    <div className="card">
      <CardHead title="Pickup point load" description="Fullest points first." actions={<Link to={link} className="btn btn-sm btn-ghost">See all <i className="ti ti-arrow-right" /></Link>} />
      <div className="card-body" style={{ display: 'grid', gap: 16 }}>
        {!data ? <div className="skel" style={{ height: 120 }} /> : busiest.map((b) => (
          <div key={b.agentId}>
            <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: 13.5, marginBottom: 6 }}>
              <b style={{ fontWeight: 500 }}>{b.pointName}</b><span className="faint">{b.city}{!b.isActive && ' · inactive'}</span>
            </div>
            <CapacityBar used={b.currentLoad} max={b.maxCapacity} />
          </div>
        ))}
      </div>
    </div>
  )
}

// ===================== Operations manager dashboard =====================

export function OpsHome() {
  const { data: open, reload } = useApi<ParcelExceptionItem[]>('/exceptions?status=Open')
  return (
    <>
      <DashboardHeader highlight={1} action={<>
        <Link to="/ops/dispatch" className="btn"><i className="ti ti-steering-wheel" /> Dispatch</Link>
        <Link to="/ops/exceptions" className="btn btn-primary"><i className="ti ti-alert-triangle" /> Exceptions</Link>
      </>} />
      <div className="grid-main">
        <div className="card">
          <CardHead title="Open exceptions" description="Problems waiting for a decision." actions={<Link to="/ops/exceptions" className="btn btn-sm btn-ghost">See all <i className="ti ti-arrow-right" /></Link>} />
          <ExceptionTable rows={open?.slice(0, 8) ?? null} onChanged={() => { reload(); refreshDashboard() }} compact />
        </div>
        <CapacityCard link="/ops/pickup-points" />
      </div>
    </>
  )
}

// ===================== Users =====================

const USER_ROLES: Role[] = ['Client', 'Agent', 'Driver', 'SortingCenter', 'Admin']

export function AdminUsers() {
  const { user } = useAuth()
  const [role, setRole] = useState<Role>('Client')
  const [pendingOnly, setPendingOnly] = useState(false)
  const [q, setQ] = useState('')
  const { data, reload } = useApi<Account[]>(`/admin/users?role=${role}&pendingOnly=${pendingOnly}`)
  const act = useAccountActions(reload)
  const rows = useMemo(() => {
    const s = q.trim().toLowerCase()
    return data?.filter((a) => !s || a.name.toLowerCase().includes(s) || a.email.toLowerCase().includes(s)) ?? null
  }, [data, q])
  const pg = usePagination(rows, 10)

  return (
    <>
      <PageHeader title="Users and approvals" description="Review partner applications, manage staff, and block or restore accounts." />
      <div className="card">
        <div className="tabs" role="tablist">
          {USER_ROLES.map((r) => (
            <button key={r} role="tab" aria-selected={role === r} className={`tab ${role === r ? 'on' : ''}`} onClick={() => { setRole(r); setQ('') }}>
              <i className={`ti ti-${ROLE_ICON[r]}`} /> {r === 'Admin' ? 'Staff' : ROLE_LABELS[r]}
            </button>
          ))}
        </div>
        <div className="table-toolbar">
          <SearchInput value={q} onChange={setQ} placeholder="Search name or email" />
          <div className="grow" />
          <label className="check"><input type="checkbox" checked={pendingOnly} onChange={(e) => setPendingOnly(e.target.checked)} /> Pending or blocked only</label>
        </div>
        {!rows ? <SkeletonRows /> : rows.length === 0 ? (
          <EmptyState icon="users" title={pendingOnly ? 'No pending accounts' : q ? 'No matches' : 'No accounts yet'} />
        ) : (
          <div className="table-wrap">
            <table className="table">
              <thead><tr><th>Account</th><th>Type</th><th className="col-opt">Joined</th><th>Status</th><th><span className="sr-only">Actions</span></th></tr></thead>
              <tbody>
                {pg.pageItems!.map((a) => {
                  const self = a.role === user?.role && a.id === user?.id
                  return (
                    <tr key={`${a.role}-${a.id}`}>
                      <td>
                        <div style={{ display: 'flex', gap: 12, alignItems: 'center' }}>
                          <span className="avatar navy" style={{ width: 32, height: 32, fontSize: 11.5 }}>{initials(a.name)}</span>
                          <div style={{ minWidth: 0 }}><span className="strong">{a.name}</span><span className="sub">{a.email}</span></div>
                        </div>
                      </td>
                      <td><span className="badge navy"><i className={`ti ti-${ROLE_ICON[a.role]}`} />{ROLE_LABELS[a.role]}</span></td>
                      <td className="muted nowrap col-opt">{formatDate(a.createdAt)}</td>
                      <td>{a.approved ? <span className="badge ok"><span className="dot" />Active</span>
                        : role === 'Client' || role === 'Admin' ? <span className="badge bad"><span className="dot" />Blocked</span>
                        : <span className="badge warn"><span className="dot" />Pending</span>}</td>
                      <td>
                        <div className="row-actions">
                          {self ? <span className="faint" style={{ fontSize: 13 }}>You</span> : !a.approved
                            ? <button className="btn btn-sm btn-primary" onClick={() => act(a, 'approve')}><i className="ti ti-check" /> {role === 'Client' || role === 'Admin' ? 'Restore' : 'Approve'}</button>
                            : <button className="btn btn-sm btn-danger" onClick={() => act(a, 'block')}><i className="ti ti-ban" /> Block</button>}
                        </div>
                      </td>
                    </tr>
                  )
                })}
              </tbody>
            </table>
          </div>
        )}
        <Pager {...pg} />
      </div>
      {role === 'Admin' && <AddStaffForm onAdded={reload} />}
    </>
  )
}

// Staff can't sign up on the public site; an admin creates their account here.
function AddStaffForm({ onAdded }: { onAdded: () => void }) {
  const [form, setForm] = useState({ fullName: '', email: '', password: '', role: 'OperationsManager' })
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const toast = useToast()

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    setError(null)
    setBusy(true)
    try {
      await api('/admin/staff', { body: form })
      toast.success('Staff account created', `${form.email} can log in at /admin/login.`)
      setForm({ fullName: '', email: '', password: '', role: form.role })
      onAdded()
    } catch (err) {
      setError((err as Error).message)
    } finally {
      setBusy(false)
    }
  }

  return (
    <form className="card" onSubmit={submit} style={{ maxWidth: 760 }}>
      <CardHead title="Add a staff member" description="Operations managers handle exceptions, returns, dispatch and capacity. Admins also manage users, pricing and settings." />
      <div className="card-body">
        <ErrorBox message={error} />
        <div className="form-grid">
          <div className="field"><label htmlFor="st-name">Full name <span className="req">*</span></label><input id="st-name" required value={form.fullName} onChange={(e) => setForm({ ...form, fullName: e.target.value })} /></div>
          <div className="field"><label htmlFor="st-role">Role <span className="req">*</span></label>
            <select id="st-role" value={form.role} onChange={(e) => setForm({ ...form, role: e.target.value })}>
              <option value="OperationsManager">Operations manager</option>
              <option value="Admin">Administrator</option>
            </select></div>
          <div className="field"><label htmlFor="st-email">Email <span className="req">*</span></label><input id="st-email" type="email" required value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} /></div>
          <div className="field"><label htmlFor="st-pass">Temporary password <span className="req">*</span></label><input id="st-pass" type="password" required minLength={8} autoComplete="new-password" value={form.password} onChange={(e) => setForm({ ...form, password: e.target.value })} /><span className="help">At least 8 characters. Share it securely.</span></div>
        </div>
        <button className="btn btn-dark" disabled={busy}>{busy ? <Spinner /> : <i className="ti ti-user-plus" />} Create account</button>
      </div>
    </form>
  )
}

// ===================== All parcels (admins and operations managers) =====================

const STATUSES = ['Created', 'LabelGenerated', 'DroppedOff', 'CollectedByDriver', 'InTransit', 'AtSortingHub', 'OutForDelivery', 'ArrivedAtPickupPoint',
  'ReadyForPickup', 'PickedUp', 'PickupExpired', 'ReturnToSenderInitiated', 'ReturnedToSender', 'Cancelled', 'Damaged', 'Lost']

export function AllParcels() {
  const [status, setStatus] = useState('')
  const { data } = useApi<ParcelSummary[]>(`/operations/parcels${status ? `?status=${status}` : ''}`)
  return (
    <>
      <PageHeader title="All parcels" description="The latest parcels across the network, with where each one is now." />
      <div className="card">
        <ParcelTable parcels={data} empty={status ? `No parcels are ${statusLabel(status).toLowerCase()}` : 'No parcels yet'} columns={['route', 'sender', 'recipient', 'price', 'status']}
          toolbar={
            <select className="input" style={{ width: 210, height: 36 }} value={status} onChange={(e) => setStatus(e.target.value)} aria-label="Filter by status">
              <option value="">All statuses</option>
              {STATUSES.map((s) => <option key={s} value={s}>{statusLabel(s)}</option>)}
            </select>
          } />
      </div>
    </>
  )
}

// ===================== Exceptions =====================

const RESOLUTIONS: [string, string, string][] = [
  ['Resumed', 'Resume delivery', 'The parcel is fine (or was found) and continues where it was.'],
  ['ReturnToSender', 'Return to sender', 'Start the return workflow; a driver brings it back to the drop-off point.'],
  ['ClosedAsLost', 'Close as lost', 'Mark the parcel lost and refund the sender.'],
  ['NoActionNeeded', 'No action needed', 'Record the problem; the parcel stays as it is.'],
]

function ResolveDialog({ item, onClose, onDone }: { item: ParcelExceptionItem; onClose: () => void; onDone: () => void }) {
  const [resolution, setResolution] = useState(item.type === 'Lost' ? 'ClosedAsLost' : item.type === 'Damaged' ? 'ReturnToSender' : 'NoActionNeeded')
  const [notes, setNotes] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const toast = useToast()
  const save = async (e: FormEvent) => {
    e.preventDefault()
    if (notes.trim().length < 3) { setError('Add a short note explaining the decision.'); return }
    setBusy(true)
    try {
      await api(`/exceptions/${item.exceptionId}/resolve`, { body: { resolution, notes: notes.trim() } })
      toast.success('Exception resolved', item.trackingNumber)
      onDone()
    } catch (err) {
      setError((err as Error).message)
      setBusy(false)
    }
  }
  return (
    <Modal title={`Resolve: ${exceptionLabel(item.type)}`} icon="checklist" onClose={onClose} onSubmit={save}
      footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button className="btn btn-primary" disabled={busy}>{busy && <Spinner />} Resolve</button></>}>
      <p className="dialog-msg">Parcel <b className="mono">{item.trackingNumber}</b> · now <StatusPill status={item.parcelStatus} /></p>
      <p className="dialog-msg" style={{ marginTop: 8 }}>“{item.description}”</p>
      <ErrorBox message={error} />
      <div className="field" style={{ marginTop: 14 }}>
        <label>Decision</label>
        <div style={{ display: 'grid', gap: 8 }}>
          {RESOLUTIONS.map(([v, label, help]) => (
            <label key={v} className={`size-opt ${resolution === v ? 'on' : ''}`} style={{ padding: '10px 14px', textAlign: 'left', alignItems: 'flex-start' }}>
              <input type="radio" name="res" checked={resolution === v} onChange={() => setResolution(v)} />
              <i className="ti ti-circle-check tick" />
              <b style={{ fontSize: 14 }}>{label}</b>
              <span className="help">{help}</span>
            </label>
          ))}
        </div>
      </div>
      <div className="field">
        <label htmlFor="res-notes">Notes <span className="req">*</span></label>
        <textarea id="res-notes" rows={2} value={notes} onChange={(e) => setNotes(e.target.value)} placeholder="Checked with the hub; outer box only…" />
      </div>
    </Modal>
  )
}

function ExceptionTable({ rows, onChanged, compact = false }: { rows: ParcelExceptionItem[] | null; onChanged: () => void; compact?: boolean }) {
  const [resolving, setResolving] = useState<ParcelExceptionItem | null>(null)
  const pg = usePagination(rows, compact ? 8 : 12)
  return (
    <>
      {!rows ? <SkeletonRows /> : rows.length === 0 ? <EmptyState icon="mood-smile" title="No exceptions" text="Problems reported by drivers, agents and hubs show up here." /> : (
        <div className="table-wrap">
          <table className="table">
            <thead><tr><th>Parcel</th><th>Problem</th>{!compact && <th className="col-opt">Reported</th>}<th>Status</th><th /></tr></thead>
            <tbody>
              {pg.pageItems!.map((e) => (
                <tr key={e.exceptionId}>
                  <td className="nowrap"><span className="strong mono">{e.trackingNumber}</span><span className="sub"><StatusPill status={e.parcelStatus} /></span></td>
                  <td style={{ minWidth: 220 }}><b style={{ fontWeight: 500 }}>{exceptionLabel(e.type)}</b><span className="sub">{e.description}</span>
                    {e.resolution && <span className="sub"><i className="ti ti-check" /> {RESOLUTIONS.find(([v]) => v === e.resolution)?.[1] ?? e.resolution}: {e.resolutionNotes}</span>}</td>
                  {!compact && <td className="muted nowrap col-opt" style={{ fontSize: 13 }}>{e.reportedBy.replace('#', ' #')}<span className="sub">{formatDate(e.reportedAt, true)}</span></td>}
                  <td><StatusPill status={e.status} /></td>
                  <td>{e.status === 'Open' && <button className="btn btn-sm btn-primary" onClick={() => setResolving(e)}>Resolve</button>}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      <Pager {...pg} />
      {resolving && <ResolveDialog item={resolving} onClose={() => setResolving(null)} onDone={() => { setResolving(null); onChanged() }} />}
    </>
  )
}

export function ExceptionsPage() {
  const [status, setStatus] = useState<'Open' | 'Resolved' | ''>('Open')
  const { data, reload } = useApi<ParcelExceptionItem[]>(`/exceptions${status ? `?status=${status}` : ''}`)
  return (
    <>
      <PageHeader title="Exceptions" description="Damaged, lost, misrouted, uncollected, full points, and driver delays." />
      <div className="card">
        <div className="tabs" role="tablist">
          {([['Open', 'Open'], ['Resolved', 'Resolved'], ['', 'All']] as const).map(([v, l]) => (
            <button key={l} role="tab" aria-selected={status === v} className={`tab ${status === v ? 'on' : ''}`} onClick={() => setStatus(v)}>
              {l} {status === v && data && <span className="count">{data.length}</span>}
            </button>
          ))}
        </div>
        <ExceptionTable rows={data} onChanged={() => { reload(); refreshDashboard() }} />
      </div>
    </>
  )
}

// ===================== Returns =====================

export function ReturnsPage() {
  const { data } = useApi<ReturnItem[]>('/operations/returns')
  const pg = usePagination(data, 12)
  return (
    <>
      <PageHeader title="Returns" description="Parcels going back to the sender: uncollected, damaged, or sent back after review."
        actions={<Link to="/ops/dispatch" className="btn"><i className="ti ti-steering-wheel" /> Assign return drivers</Link>} />
      <div className="card">
        {!data ? <SkeletonRows /> : data.length === 0 ? <EmptyState icon="arrow-back-up" title="No returns" /> : (
          <div className="table-wrap">
            <table className="table">
              <thead><tr><th>Parcel</th><th>Reason</th><th className="col-opt">Sender</th><th className="col-opt">Back to</th><th>Return</th><th className="col-opt">Started</th></tr></thead>
              <tbody>
                {pg.pageItems!.map((r) => (
                  <tr key={r.returnId}>
                    <td className="nowrap"><span className="strong mono">{r.trackingNumber}</span><span className="sub"><StatusPill status={r.parcelStatus} /></span></td>
                    <td className="muted" style={{ minWidth: 200 }}>{r.reason}</td>
                    <td className="muted nowrap col-opt">{r.senderName}</td>
                    <td className="muted nowrap col-opt">{r.returnTo}</td>
                    <td><StatusPill status={r.returnStatus} />{r.returnedAt && <span className="sub">{formatDate(r.returnedAt)}</span>}</td>
                    <td className="muted nowrap col-opt">{formatDate(r.createdAt)}</td>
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

// ===================== Pickup points =====================

function PointDialog({ point, onClose, onSaved }: { point: PickupPoint; onClose: () => void; onSaved: () => void }) {
  const [v, setV] = useState({ ...point, maxCapacity: String(point.maxCapacity) })
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const toast = useToast()
  const set = <K extends keyof typeof v>(k: K, val: (typeof v)[K]) => setV((x) => ({ ...x, [k]: val }))
  const save = async (e: FormEvent) => {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      await api(`/operations/pickup-points/${point.agentId}`, {
        method: 'PUT',
        body: { ...v, maxCapacity: Number(v.maxCapacity) },
      })
      toast.success('Pickup point updated', v.pointName)
      onSaved()
    } catch (err) {
      setError((err as Error).message)
      setBusy(false)
    }
  }
  return (
    <Modal title={`Edit ${point.pointName}`} icon="building-store" width={640} onClose={onClose} onSubmit={save}
      footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button className="btn btn-primary" disabled={busy}>{busy && <Spinner />} Save</button></>}>
      <ErrorBox message={error} />
      <div className="form-grid">
        <div className="field"><label htmlFor="pt-name">Name</label><input id="pt-name" required value={v.pointName} onChange={(e) => set('pointName', e.target.value)} /></div>
        <div className="field"><label htmlFor="pt-type">Type</label>
          <select id="pt-type" value={v.pointType} onChange={(e) => set('pointType', e.target.value)}>
            <option value="Shop">Partner shop</option><option value="Branch">Snappick branch</option><option value="Locker">Locker</option>
          </select></div>
        <div className="field"><label htmlFor="pt-addr">Address</label><input id="pt-addr" required value={v.address} onChange={(e) => set('address', e.target.value)} /></div>
        <div className="field"><label htmlFor="pt-city">City</label><input id="pt-city" required value={v.city} onChange={(e) => set('city', e.target.value)} /></div>
        <div className="field"><label htmlFor="pt-contact">Contact person</label><input id="pt-contact" value={v.contactPerson} onChange={(e) => set('contactPerson', e.target.value)} /></div>
        <div className="field"><label htmlFor="pt-phone">Phone</label><input id="pt-phone" value={v.phone} onChange={(e) => set('phone', e.target.value)} /></div>
        <div className="field"><label htmlFor="pt-hours">Opening hours</label><input id="pt-hours" value={v.openingHours} onChange={(e) => set('openingHours', e.target.value)} /></div>
        <div className="field"><label htmlFor="pt-cap">Max capacity</label><input id="pt-cap" type="number" min={Math.max(1, point.currentLoad)} required value={v.maxCapacity} onChange={(e) => set('maxCapacity', e.target.value)} />
          <span className="help">{point.currentLoad} parcels there now.</span></div>
      </div>
      <label className="check" style={{ marginBottom: 14 }}>
        <input type="checkbox" checked={v.isActive} onChange={(e) => set('isActive', e.target.checked)} />
        <span>Active: customers can choose this point for new shipments</span>
      </label>
      <div className="field">
        <label>Location</label>
        <LocationPicker value={{ latitude: v.latitude, longitude: v.longitude }} onChange={(latitude, longitude) => setV((x) => ({ ...x, latitude, longitude }))} height={220} />
      </div>
    </Modal>
  )
}

export function PickupPointsAdmin() {
  const { data, reload } = useApi<PickupPoint[]>('/operations/pickup-points')
  const [q, setQ] = useState('')
  const [edit, setEdit] = useState<PickupPoint | null>(null)
  const rows = useMemo(() => data?.filter((p) => !q || `${p.pointName} ${p.city} ${p.address}`.toLowerCase().includes(q.toLowerCase())) ?? null, [data, q])
  const pg = usePagination(rows, 12)
  return (
    <>
      <PageHeader title="Pickup points" description="Details, opening hours, capacity, and whether each point accepts new shipments." />
      <div className="card">
        <div className="table-toolbar"><SearchInput value={q} onChange={setQ} placeholder="Search name, city, address" /></div>
        {!rows ? <SkeletonRows /> : rows.length === 0 ? <EmptyState icon="building-store" title="No pickup points" /> : (
          <div className="table-wrap">
            <table className="table">
              <thead><tr><th>Point</th><th className="col-opt">Contact</th><th style={{ width: '28%' }}>Capacity</th><th>Status</th><th /></tr></thead>
              <tbody>
                {pg.pageItems!.map((p) => (
                  <tr key={p.agentId}>
                    <td><span className="strong">{p.pointName}</span><span className="sub">{p.pointType} · {p.address}, {p.city}</span></td>
                    <td className="muted col-opt" style={{ fontSize: 13 }}>{p.contactPerson || '—'}<span className="sub">{p.phone}</span><span className="sub">{p.openingHours}</span></td>
                    <td><CapacityBar used={p.currentLoad} max={p.maxCapacity} /></td>
                    <td>{p.isActive ? <span className="badge ok"><span className="dot" />Active</span> : <span className="badge gray"><span className="dot" />Inactive</span>}</td>
                    <td><button className="btn btn-sm" onClick={() => setEdit(p)}><i className="ti ti-pencil" /> Edit</button></td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        <Pager {...pg} />
      </div>
      {edit && <PointDialog point={edit} onClose={() => setEdit(null)} onSaved={() => { setEdit(null); reload() }} />}
    </>
  )
}

// ===================== Pricing =====================

// How each pricing model calculates a price (the strategy each service type uses).
const PRICING_MODELS: [PricingModelName, string, string][] = [
  ['Standard', 'Standard', 'Size price × multiplier, plus the per-kg rate above 1 kg.'],
  ['Express', 'Express', 'Like Standard, with a minimum price of $6 for priority handling.'],
  ['Economy', 'Economy', 'Like Standard, but the first 2 kg are included.'],
  ['ReturnShipment', 'Return', 'Flat price per size, no weight charge.'],
]
const modelName = (m: string) => PRICING_MODELS.find(([v]) => v === m)?.[1] ?? m

function OnOff({ on }: { on: boolean }) {
  return on ? <span className="badge ok"><span className="dot" />On</span> : <span className="badge gray"><span className="dot" />Off</span>
}

export function AdminPricing() {
  const { data: sizes, reload: reloadSizes } = useApi<ParcelSize[]>('/admin/parcel-sizes')
  const { data: rules, reload: reloadRules } = useApi<PricingRule[]>('/admin/service-types')
  const [editSize, setEditSize] = useState<Partial<ParcelSize> | null>(null)
  const [editRule, setEditRule] = useState<Partial<PricingRule> | null>(null)
  const confirm = useConfirm()
  const toast = useToast()

  // Delete when nothing uses it; otherwise the API explains it can only be switched off.
  const remove = async (kind: 'size' | 'service', id: number, name: string, usedBy: number) => {
    const ok = await confirm({
      title: `Delete ${name}?`, danger: true, confirmLabel: 'Delete',
      message: usedBy > 0
        ? `${name} is used by ${usedBy} shipment${usedBy === 1 ? '' : 's'}, so it can't be deleted. Switch it off instead to stop offering it.`
        : `${name} will be removed. Shipments already booked are not affected.`,
    })
    if (ok === null) return
    try {
      await api(`/admin/${kind === 'size' ? 'parcel-sizes' : 'service-types'}/${id}`, { method: 'DELETE' })
      toast.success(`${name} deleted`)
      if (kind === 'size') reloadSizes(); else reloadRules()
    } catch (e) {
      toast.error('Couldn’t delete', (e as Error).message)
    }
  }

  return (
    <>
      <PageHeader title="Pricing" description="Price = size base price × service multiplier + weight charge + optional insurance. Changes apply to new shipments and are audited." />
      <div className="card" style={{ marginBottom: 20 }}>
        <CardHead title="Service types" description="What customers choose when they book. Each one uses a pricing model; you set its numbers."
          actions={<button className="btn btn-sm btn-primary" onClick={() => setEditRule({})}><i className="ti ti-plus" /> Add service type</button>} />
        {!rules ? <SkeletonRows rows={4} /> : (
          <div className="table-wrap">
            <table className="table">
              <thead><tr><th>Service</th><th className="col-opt">Pricing model</th><th className="right">Multiplier</th><th className="right">Per kg</th><th className="right col-opt">Days</th><th className="right col-opt">Shipments</th><th>Status</th><th /></tr></thead>
              <tbody>
                {rules.map((r) => (
                  <tr key={r.pricingRuleId}>
                    <td><span className="strong">{r.displayName}</span> <span className="mono faint" style={{ fontSize: 12 }}>{r.code}</span><span className="sub">{r.description}</span></td>
                    <td className="muted col-opt">{modelName(r.pricingModel)}</td>
                    <td className="right">× {r.priceMultiplier}</td>
                    <td className="right">{money(r.perKgRate)}</td>
                    <td className="right col-opt">{r.deliveryDays}</td>
                    <td className="right col-opt">{r.usedBy}</td>
                    <td><OnOff on={r.isActive} /></td>
                    <td>
                      <div className="row-actions">
                        <button className="btn btn-sm" onClick={() => setEditRule(r)}><i className="ti ti-pencil" /> Edit</button>
                        <button className="btn btn-sm btn-ghost" aria-label={`Delete ${r.displayName}`} onClick={() => remove('service', r.pricingRuleId, r.displayName, r.usedBy)}><i className="ti ti-trash" /></button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
      <div className="card">
        <CardHead title="Parcel sizes" description="Base price and weight limit per size."
          actions={<button className="btn btn-sm btn-primary" onClick={() => setEditSize({})}><i className="ti ti-plus" /> Add size</button>} />
        {!sizes ? <SkeletonRows rows={4} /> : (
          <div className="table-wrap">
            <table className="table">
              <thead><tr><th>Size</th><th className="col-opt">Dimensions</th><th className="right">Max weight</th><th className="right">Base price</th><th className="right col-opt">Shipments</th><th>Status</th><th /></tr></thead>
              <tbody>
                {sizes.map((s) => (
                  <tr key={s.parcelSizeId}>
                    <td><div style={{ display: 'flex', alignItems: 'center', gap: 12 }}><span className="kpi-icon" style={{ fontWeight: 700, fontSize: 13 }}>{s.code}</span><span className="strong">{s.name}</span></div></td>
                    <td className="muted col-opt">{s.sizeLabel.split('·')[1]?.trim() ?? s.sizeLabel}</td>
                    <td className="right">{s.maxWeightKg} kg</td>
                    <td className="right strong">{money(s.basePrice)}</td>
                    <td className="right col-opt">{s.usedBy}</td>
                    <td><OnOff on={s.isActive} /></td>
                    <td>
                      <div className="row-actions">
                        <button className="btn btn-sm" onClick={() => setEditSize(s)}><i className="ti ti-pencil" /> Edit</button>
                        <button className="btn btn-sm btn-ghost" aria-label={`Delete ${s.name}`} onClick={() => remove('size', s.parcelSizeId, s.name, s.usedBy)}><i className="ti ti-trash" /></button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>
      {editSize && <SizeDialog initial={editSize} onClose={() => setEditSize(null)} onSaved={() => { setEditSize(null); reloadSizes() }} />}
      {editRule && <RuleDialog initial={editRule} onClose={() => setEditRule(null)} onSaved={() => { setEditRule(null); reloadRules() }} />}
    </>
  )
}

function SizeDialog({ initial, onClose, onSaved }: { initial: Partial<ParcelSize>; onClose: () => void; onSaved: () => void }) {
  const [v, setV] = useState({
    code: initial.code ?? '', name: initial.name ?? '', sizeLabel: initial.sizeLabel ?? '',
    maxWeightKg: initial.maxWeightKg?.toString() ?? '', basePrice: initial.basePrice?.toString() ?? '', isActive: initial.isActive ?? true,
  })
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const toast = useToast()
  const save = async (e: FormEvent) => {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      const body = { ...v, maxWeightKg: Number(v.maxWeightKg), basePrice: Number(v.basePrice) }
      if (initial.parcelSizeId) await api(`/admin/parcel-sizes/${initial.parcelSizeId}`, { method: 'PUT', body })
      else await api('/admin/parcel-sizes', { body })
      toast.success(initial.parcelSizeId ? 'Size updated' : 'Size added', v.name)
      onSaved()
    } catch (err) {
      setError((err as Error).message)
      setBusy(false)
    }
  }
  return (
    <Modal title={initial.parcelSizeId ? `Edit ${initial.name}` : 'Add a parcel size'} icon="box" onClose={onClose} onSubmit={save}
      footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button className="btn btn-primary" disabled={busy}>{busy && <Spinner />} Save</button></>}>
      <ErrorBox message={error} />
      <div className="form-grid">
        <div className="field"><label htmlFor="sz-code">Code</label><input id="sz-code" required maxLength={4} placeholder="M" value={v.code} onChange={(e) => setV({ ...v, code: e.target.value })} /></div>
        <div className="field"><label htmlFor="sz-name">Name</label><input id="sz-name" required placeholder="Medium" value={v.name} onChange={(e) => setV({ ...v, name: e.target.value })} /></div>
        <div className="field full"><label htmlFor="sz-label">Size label</label><input id="sz-label" required placeholder="M · up to 40x30x20 cm" value={v.sizeLabel} onChange={(e) => setV({ ...v, sizeLabel: e.target.value })} /></div>
        <div className="field"><label htmlFor="sz-w">Max weight (kg)</label><input id="sz-w" type="number" step="0.1" min="0.1" required value={v.maxWeightKg} onChange={(e) => setV({ ...v, maxWeightKg: e.target.value })} /></div>
        <div className="field"><label htmlFor="sz-p">Base price ($)</label><input id="sz-p" type="number" step="0.01" min="0" required value={v.basePrice} onChange={(e) => setV({ ...v, basePrice: e.target.value })} /></div>
      </div>
      <label className="check"><input type="checkbox" checked={v.isActive} onChange={(e) => setV({ ...v, isActive: e.target.checked })} /> <span>Customers can choose this size</span></label>
    </Modal>
  )
}

const NEW_RULE: Omit<PricingRule, 'pricingRuleId' | 'usedBy'> = {
  code: '', pricingModel: 'Standard', displayName: '', description: '', priceMultiplier: 1, perKgRate: 0.5,
  insuranceRatePercent: 2, minInsuranceFee: 1, deliveryDays: 3, isActive: true,
}

function RuleDialog({ initial, onClose, onSaved }: { initial: Partial<PricingRule>; onClose: () => void; onSaved: () => void }) {
  const [v, setV] = useState({ ...NEW_RULE, ...initial })
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const toast = useToast()
  const editing = !!initial.pricingRuleId
  const num = (k: keyof PricingRule) => (e: React.ChangeEvent<HTMLInputElement>) => setV({ ...v, [k]: Number(e.target.value) })
  const save = async (e: FormEvent) => {
    e.preventDefault()
    setBusy(true)
    setError(null)
    try {
      const { pricingRuleId: _id, usedBy: _used, ...body } = v as PricingRule
      if (editing) await api(`/admin/service-types/${initial.pricingRuleId}`, { method: 'PUT', body })
      else await api('/admin/service-types', { body })
      toast.success(editing ? 'Service type updated' : 'Service type added', v.displayName)
      onSaved()
    } catch (err) {
      setError((err as Error).message)
      setBusy(false)
    }
  }
  return (
    <Modal title={editing ? `Edit ${initial.displayName}` : 'Add a service type'} icon="tag" onClose={onClose} onSubmit={save}
      footer={<><button type="button" className="btn" onClick={onClose}>Cancel</button><button className="btn btn-primary" disabled={busy}>{busy && <Spinner />} Save</button></>}>
      <ErrorBox message={error} />
      <div className="form-grid">
        <div className="field"><label htmlFor="r-name">Name</label><input id="r-name" required placeholder="Same day" value={v.displayName} onChange={(e) => setV({ ...v, displayName: e.target.value })} /></div>
        <div className="field"><label htmlFor="r-code">Label code</label><input id="r-code" required minLength={2} maxLength={6} pattern="[A-Za-z0-9]{2,6}" placeholder="SDY" value={v.code} onChange={(e) => setV({ ...v, code: e.target.value.toUpperCase() })} />
          <span className="help">Printed on the shipping label.</span></div>
        <div className="field full"><label htmlFor="r-desc">Description</label><input id="r-desc" placeholder="Shown to customers when they book" value={v.description} onChange={(e) => setV({ ...v, description: e.target.value })} /></div>
        <div className="field full"><label htmlFor="r-model">Pricing model</label>
          <select id="r-model" value={v.pricingModel} onChange={(e) => setV({ ...v, pricingModel: e.target.value as PricingModelName })}>
            {PRICING_MODELS.map(([m, label]) => <option key={m} value={m}>{label}</option>)}
          </select>
          <span className="help">{PRICING_MODELS.find(([m]) => m === v.pricingModel)?.[2]}</span></div>
        <div className="field"><label htmlFor="r-mult">Price multiplier</label><input id="r-mult" type="number" step="0.01" min={0.1} max={10} required value={v.priceMultiplier} onChange={num('priceMultiplier')} /></div>
        <div className="field"><label htmlFor="r-kg">Per extra kg ($)</label><input id="r-kg" type="number" step="0.01" min={0} required value={v.perKgRate} onChange={num('perKgRate')} /></div>
        <div className="field"><label htmlFor="r-ins">Insurance (% of value)</label><input id="r-ins" type="number" step="0.1" min={0} max={100} required value={v.insuranceRatePercent} onChange={num('insuranceRatePercent')} /></div>
        <div className="field"><label htmlFor="r-min">Minimum insurance ($)</label><input id="r-min" type="number" step="0.01" min={0} required value={v.minInsuranceFee} onChange={num('minInsuranceFee')} /></div>
        <div className="field"><label htmlFor="r-days">Delivery days</label><input id="r-days" type="number" min={0} max={60} required value={v.deliveryDays} onChange={num('deliveryDays')} /></div>
      </div>
      <label className="check"><input type="checkbox" checked={v.isActive} onChange={(e) => setV({ ...v, isActive: e.target.checked })} /> <span>Customers can book this service</span></label>
    </Modal>
  )
}

// ===================== Settings =====================

export function AdminSettings() {
  const { data, reload } = useApi<Setting[]>('/admin/settings')
  const [values, setValues] = useState<Record<string, string>>({})
  const [busy, setBusy] = useState<string | null>(null)
  const toast = useToast()
  const save = async (s: Setting) => {
    setBusy(s.key)
    try {
      await api(`/admin/settings/${encodeURIComponent(s.key)}`, { method: 'PUT', body: { value: values[s.key] ?? s.value } })
      toast.success('Setting saved', s.description)
      setValues((v) => { const n = { ...v }; delete n[s.key]; return n })
      reload()
    } catch (e) {
      toast.error('Couldn’t save', (e as Error).message)
    } finally {
      setBusy(null)
    }
  }
  return (
    <>
      <PageHeader title="Settings" description="Pickup periods, reminders, and what's printed on labels. Changes are audited." />
      <div className="card" style={{ maxWidth: 860 }}>
        {!data ? <SkeletonRows rows={5} /> : (
          <div>
            {data.map((s) => {
              const value = values[s.key] ?? s.value
              const dirty = value !== s.value
              return (
                <div key={s.key} className="setting-row">
                  <div style={{ minWidth: 0 }}>
                    <b>{s.description}</b>
                    <div className="faint mono" style={{ fontSize: 12 }}>{s.key}</div>
                  </div>
                  <input className="input" aria-label={s.description} value={value} onChange={(e) => setValues((v) => ({ ...v, [s.key]: e.target.value }))}
                    inputMode={/Days/.test(s.key) ? 'numeric' : undefined} />
                  <button className="btn btn-sm btn-primary" disabled={!dirty || busy === s.key} onClick={() => save(s)}>{busy === s.key ? <Spinner /> : 'Save'}</button>
                </div>
              )
            })}
          </div>
        )}
      </div>
    </>
  )
}

// ===================== Reports =====================

const toIso = (d: Date) => d.toISOString().slice(0, 10)

export function ReportsPage() {
  const { data: catalog } = useApi<ReportInfo[]>('/operations/reports')
  const [key, setKey] = useState('parcels-by-status')
  const [from, setFrom] = useState(() => toIso(new Date(Date.now() - 30 * 86400000)))
  const [to, setTo] = useState(() => toIso(new Date()))
  const { data: report, loading, error } = useApi<Report>(`/operations/reports/${key}?from=${from}&to=${to}T23:59:59`)
  const toast = useToast()

  // A chart for reports whose second column is a number per row.
  const chart = useMemo(() => {
    if (!report || report.rows.length === 0 || report.rows.length > 20) return null
    const values = report.rows.map((r) => Number((r[1] ?? '').replace(/[$,%]/g, '')))
    return values.every((v) => Number.isFinite(v)) ? report.rows.map((r, i) => ({ label: r[0]!, value: values[i]! })) : null
  }, [report])

  const exportCsv = () => {
    if (!report) return
    const cell = (v: string) => (/[",\n]/.test(v) ? `"${v.replace(/"/g, '""')}"` : v)
    const csv = [report.columns, ...report.rows].map((r) => r.map(cell).join(',')).join('\n')
    const url = URL.createObjectURL(new Blob([csv], { type: 'text/csv' }))
    Object.assign(document.createElement('a'), { href: url, download: `snappick-${report.key}-${from}-${to}.csv` }).click()
    setTimeout(() => URL.revokeObjectURL(url), 5000)
    toast.success('Report exported', `snappick-${report.key}.csv`)
  }

  return (
    <>
      <PageHeader title="Reports" description="Operations, capacity, drivers, incidents, customers and finance."
        actions={<button className="btn btn-primary" onClick={exportCsv} disabled={!report}><i className="ti ti-download" /> Export CSV</button>} />
      <div className="reports-layout">
        <nav className="card report-list" aria-label="Reports">
          {(catalog ?? []).map((r) => (
            <button key={r.key} className={key === r.key ? 'on' : ''} onClick={() => setKey(r.key)}>
              <b>{r.title}</b><span>{r.description}</span>
            </button>
          ))}
        </nav>
        <div className="stack" style={{ minWidth: 0 }}>
          <div className="card">
            <div className="table-toolbar">
              <label className="faint" htmlFor="r-from" style={{ fontSize: 13 }}>From</label>
              <input id="r-from" className="input" type="date" value={from} max={to} onChange={(e) => setFrom(e.target.value)} style={{ width: 160, height: 36 }} />
              <label className="faint" htmlFor="r-to" style={{ fontSize: 13 }}>to</label>
              <input id="r-to" className="input" type="date" value={to} min={from} onChange={(e) => setTo(e.target.value)} style={{ width: 160, height: 36 }} />
              <span className="help">Some reports (status, capacity, customers, finance) cover all time.</span>
            </div>
            <ErrorBox message={error} />
            {report && report.totals.length > 0 && (
              <div className="kpis" style={{ padding: '0 20px', marginBottom: 0, gridTemplateColumns: `repeat(${Math.min(4, report.totals.length)}, minmax(0, 1fr))` }}>
                {report.totals.map((t) => (
                  <div className="kpi" key={t.label}><span className="kpi-label">{t.label}</span><span className="kpi-value" style={{ fontSize: 22 }}>{t.value}</span></div>
                ))}
              </div>
            )}
            {chart && <div className="card-body"><HBarChart data={chart} /></div>}
            {!report || loading ? <SkeletonRows /> : report.rows.length === 0 ? <EmptyState icon="chart-bar" title="No data for this period" /> : (
              <div className="table-wrap">
                <table className="table report-table">
                  <thead><tr>{report.columns.map((c, i) => <th key={c} className={i > 0 ? 'right' : ''}>{c}</th>)}</tr></thead>
                  <tbody>{report.rows.map((r, i) => <tr key={i}>{r.map((v, j) => <td key={j} className={j > 0 ? 'right' : 'strong'}>{v}</td>)}</tr>)}</tbody>
                </table>
              </div>
            )}
          </div>
        </div>
      </div>
    </>
  )
}

// ===================== Audit log =====================

function Diff({ oldValues, newValues }: { oldValues: string | null; newValues: string | null }) {
  const before = oldValues ? JSON.parse(oldValues) as Record<string, unknown> : {}
  const after = newValues ? JSON.parse(newValues) as Record<string, unknown> : {}
  const keys = [...new Set([...Object.keys(before), ...Object.keys(after)])]
  const changed = keys.filter((k) => JSON.stringify(before[k]) !== JSON.stringify(after[k]))
  const show = oldValues && newValues ? changed : keys
  const fmt = (v: unknown) => (v === null || v === undefined ? '—' : typeof v === 'object' ? JSON.stringify(v) : String(v))
  if (show.length === 0) return <span className="faint">No field changes.</span>
  return (
    <table className="table mono" style={{ fontSize: 12.5, background: 'var(--surface)' }}>
      <thead><tr><th>Field</th><th>Before</th><th>After</th></tr></thead>
      <tbody>
        {show.map((k) => (
          <tr key={k}>
            <td className="strong">{k}</td>
            <td style={{ color: oldValues ? 'var(--bad)' : 'var(--text-3)' }}>{oldValues ? fmt(before[k]) : '—'}</td>
            <td style={{ color: newValues ? 'var(--ok)' : 'var(--text-3)' }}>{newValues ? fmt(after[k]) : '—'}</td>
          </tr>
        ))}
      </tbody>
    </table>
  )
}

const ACTOR_ROLES = ['Admin', 'OperationsManager', 'Client', 'Agent', 'Driver', 'SortingCenter', 'System']

export function AdminAudit() {
  const [actor, setActor] = useState('')
  const { data } = useApi<AuditLog[]>(`/admin/audit-logs?take=500${actor ? `&actorRole=${actor}` : ''}`)
  const [open, setOpen] = useState<number | null>(null)
  const [table, setTable] = useState('')
  const [q, setQ] = useState('')
  const tables = useMemo(() => [...new Set(data?.map((l) => l.tableName))].sort(), [data])
  const rows = useMemo(() => data?.filter((l) =>
    (!table || l.tableName === table) &&
    (!q || `${l.actorName} ${l.tableName} ${l.recordId} ${l.action}`.toLowerCase().includes(q.toLowerCase()))) ?? null, [data, table, q])
  const pg = usePagination(rows, 15)

  return (
    <>
      <PageHeader title="Audit log" description="Important changes by every user (shipments, movements, pickups, exceptions, pricing, capacity) and every staff change." />
      <Alert tone="info">Click a row to see which fields changed. Passwords and pickup codes are never recorded.</Alert>
      <div className="card">
        <div className="table-toolbar">
          <SearchInput value={q} onChange={setQ} placeholder="Search user, table, record…" />
          <div className="grow" />
          <select className="input" style={{ width: 190, height: 36 }} value={actor} onChange={(e) => setActor(e.target.value)} aria-label="Filter by user type">
            <option value="">All users</option>
            {ACTOR_ROLES.map((r) => <option key={r} value={r}>{ROLE_LABELS[r as Role] ?? r}</option>)}
          </select>
          <select className="input" style={{ width: 190, height: 36 }} value={table} onChange={(e) => setTable(e.target.value)} aria-label="Filter by table">
            <option value="">All tables</option>
            {tables.map((t) => <option key={t} value={t}>{t}</option>)}
          </select>
        </div>
        {!rows ? <SkeletonRows /> : rows.length === 0 ? <EmptyState icon="file-search" title={data?.length ? 'No matches' : 'No changes recorded yet'} /> : (
          <div className="table-wrap">
            <table className="table">
              <thead><tr><th>When</th><th>By</th><th>Action</th><th>Table</th><th className="col-opt">Record</th><th /></tr></thead>
              <tbody>
                {pg.pageItems!.map((l) => (
                  <Fragment key={l.logId}>
                    <tr className="clickable" onClick={() => setOpen(open === l.logId ? null : l.logId)} aria-expanded={open === l.logId}>
                      <td className="muted nowrap">{formatDate(l.createdAt, true)}</td>
                      <td className="nowrap">
                        <span style={{ display: 'inline-flex', alignItems: 'center', gap: 8 }}>
                          <span className="avatar navy" style={{ width: 26, height: 26, fontSize: 10.5 }}>{initials(l.actorName || 'System')}</span>
                          <span>{l.actorName || 'System'}<span className="sub">{ROLE_LABELS[l.actorRole as Role] ?? (l.actorRole || 'Automatic')}</span></span>
                        </span>
                      </td>
                      <td><span className={`badge ${l.action === 'Delete' ? 'bad' : l.action === 'Create' ? 'ok' : 'info'}`}>{l.action}</span></td>
                      <td className="mono">{l.tableName}</td>
                      <td className="mono muted col-opt">#{l.recordId}</td>
                      <td className="right"><i className={`ti ti-chevron-${open === l.logId ? 'up' : 'down'} faint`} /></td>
                    </tr>
                    {open === l.logId && (
                      <tr><td colSpan={6} style={{ background: 'var(--surface-2)', padding: 16 }}>
                        <div className="card" style={{ overflow: 'hidden' }}><Diff oldValues={l.oldValues} newValues={l.newValues} /></div>
                      </td></tr>
                    )}
                  </Fragment>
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
