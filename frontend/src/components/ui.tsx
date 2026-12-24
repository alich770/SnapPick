import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type FormEvent, type ReactNode } from 'react'

// ---------------------------------------------------------------------------
// Toasts
// ---------------------------------------------------------------------------

type ToastTone = 'success' | 'error' | 'info'
interface ToastItem { id: number; tone: ToastTone; title: string; message?: string }

const ToastContext = createContext<(t: Omit<ToastItem, 'id'>) => void>(() => {})

const TOAST_ICON: Record<ToastTone, string> = { success: 'circle-check', error: 'alert-circle', info: 'info-circle' }

export function ToastProvider({ children }: { children: ReactNode }) {
  const [toasts, setToasts] = useState<ToastItem[]>([])
  const dismiss = useCallback((id: number) => setToasts((t) => t.filter((x) => x.id !== id)), [])
  const push = useCallback((t: Omit<ToastItem, 'id'>) => {
    const id = Date.now() + Math.random()
    setToasts((list) => [...list.slice(-3), { ...t, id }])
    setTimeout(() => dismiss(id), t.tone === 'error' ? 6000 : 4000)
  }, [dismiss])

  return (
    <ToastContext.Provider value={push}>
      {children}
      <div className="toasts" role="status" aria-live="polite">
        {toasts.map((t) => (
          <div key={t.id} className={`toast ${t.tone}`}>
            <i className={`ti ti-${TOAST_ICON[t.tone]}`} aria-hidden />
            <div>
              <b>{t.title}</b>
              {t.message && <p>{t.message}</p>}
            </div>
            <button className="x" aria-label="Dismiss" onClick={() => dismiss(t.id)}><i className="ti ti-x" /></button>
          </div>
        ))}
      </div>
    </ToastContext.Provider>
  )
}

export function useToast() {
  const push = useContext(ToastContext)
  return useMemo(() => ({
    success: (title: string, message?: string) => push({ tone: 'success', title, message }),
    error: (title: string, message?: string) => push({ tone: 'error', title, message }),
    info: (title: string, message?: string) => push({ tone: 'info', title, message }),
  }), [push])
}

// ---------------------------------------------------------------------------
// Confirm dialog (optionally asks for a short text, e.g. a failure reason)
// ---------------------------------------------------------------------------

export interface ConfirmOptions {
  title: string
  message?: ReactNode
  confirmLabel?: string
  danger?: boolean
  icon?: string
  input?: { label: string; placeholder?: string }
}

type Resolver = (value: string | null) => void
const ConfirmContext = createContext<(o: ConfirmOptions) => Promise<string | null>>(async () => null)

export function ConfirmProvider({ children }: { children: ReactNode }) {
  const [state, setState] = useState<{ options: ConfirmOptions; resolve: Resolver } | null>(null)
  const confirm = useCallback((options: ConfirmOptions) => new Promise<string | null>((resolve) => setState({ options, resolve })), [])
  const close = (value: string | null) => { state?.resolve(value); setState(null) }

  return (
    <ConfirmContext.Provider value={confirm}>
      {children}
      {state && <ConfirmDialog options={state.options} onClose={close} />}
    </ConfirmContext.Provider>
  )
}

/** Resolves to null when cancelled, otherwise to the entered text ('' when there's no input). */
export const useConfirm = () => useContext(ConfirmContext)

function ConfirmDialog({ options, onClose }: { options: ConfirmOptions; onClose: (v: string | null) => void }) {
  const [text, setText] = useState('')
  const [error, setError] = useState<string | null>(null)
  const cancelRef = useRef<HTMLButtonElement>(null)

  useEffect(() => {
    if (!options.input) cancelRef.current?.focus()
    const onKey = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose(null) }
    window.addEventListener('keydown', onKey)
    return () => window.removeEventListener('keydown', onKey)
  }, [onClose, options.input])

  const submit = (e: FormEvent) => {
    e.preventDefault()
    if (options.input && !text.trim()) { setError('Enter a reason to continue.'); return }
    onClose(text.trim())
  }

  return (
    <div className="overlay" onMouseDown={(e) => e.target === e.currentTarget && onClose(null)}>
      <form className="dialog" role="alertdialog" aria-modal="true" aria-labelledby="dlg-title" onSubmit={submit}>
        <div className={`dialog-icon ${options.danger ? 'danger' : ''}`}>
          <i className={`ti ti-${options.icon ?? (options.danger ? 'alert-triangle' : 'help-circle')}`} />
        </div>
        <h2 id="dlg-title">{options.title}</h2>
        {options.message && <div className="dialog-msg">{options.message}</div>}
        {options.input && (
          <div className="field">
            <label htmlFor="dlg-input">{options.input.label} <span className="req">*</span></label>
            <input id="dlg-input" autoFocus placeholder={options.input.placeholder} value={text}
              onChange={(e) => { setText(e.target.value); setError(null) }} aria-invalid={!!error} />
            {error && <span className="help" style={{ color: 'var(--bad)' }}>{error}</span>}
          </div>
        )}
        <div className="dialog-actions">
          <button type="button" ref={cancelRef} className="btn" onClick={() => onClose(null)}>Cancel</button>
          <button type="submit" className={`btn ${options.danger ? 'btn-danger-solid' : 'btn-primary'}`}>{options.confirmLabel ?? 'Confirm'}</button>
        </div>
      </form>
    </div>
  )
}

// ---------------------------------------------------------------------------
// Layout helpers
// ---------------------------------------------------------------------------

export function PageHeader({ title, description, actions }: { title: ReactNode; description?: ReactNode; actions?: ReactNode }) {
  return (
    <div className="page-head">
      <div>
        <h1>{title}</h1>
        {description && <p>{description}</p>}
      </div>
      {actions && <div className="actions">{actions}</div>}
    </div>
  )
}

export function CardHead({ title, description, actions }: { title: ReactNode; description?: ReactNode; actions?: ReactNode }) {
  return (
    <div className="card-head">
      <div>
        <h2>{title}</h2>
        {description && <p>{description}</p>}
      </div>
      {actions}
    </div>
  )
}

export function EmptyState({ icon = 'inbox', title, text, action }: { icon?: string; title: string; text?: string; action?: ReactNode }) {
  return (
    <div className="empty">
      <div className="empty-icon"><i className={`ti ti-${icon}`} /></div>
      <h3>{title}</h3>
      {text && <p>{text}</p>}
      {action}
    </div>
  )
}

export function SkeletonRows({ rows = 5, cols = 4 }: { rows?: number; cols?: number }) {
  return (
    <div aria-busy="true" aria-label="Loading">
      {Array.from({ length: rows }, (_, r) => (
        <div className="skel-row" key={r}>
          {Array.from({ length: cols }, (_, c) => (
            <div key={c} className="skel" style={{ height: 14, flex: c === 0 ? 1.2 : 1, opacity: 1 - r * 0.12 }} />
          ))}
        </div>
      ))}
    </div>
  )
}

export function Alert({ tone = 'error', children }: { tone?: 'error' | 'success' | 'info' | 'warn'; children: ReactNode }) {
  const icon = { error: 'alert-circle', success: 'circle-check', info: 'info-circle', warn: 'alert-triangle' }[tone]
  return <div className={`alert alert-${tone}`} role={tone === 'error' ? 'alert' : undefined}><i className={`ti ti-${icon}`} /><div>{children}</div></div>
}

export function Spinner() {
  return <span className="spinner" aria-hidden />
}

export function SearchInput({ value, onChange, placeholder = 'Search' }: { value: string; onChange: (v: string) => void; placeholder?: string }) {
  return (
    <div className="input-icon search">
      <i className="ti ti-search" />
      <input className="input" type="search" placeholder={placeholder} aria-label={placeholder} value={value} onChange={(e) => onChange(e.target.value)} />
    </div>
  )
}

// ---------------------------------------------------------------------------
// Pagination
// ---------------------------------------------------------------------------

export function usePagination<T>(items: T[] | null, pageSize = 10) {
  const [page, setPage] = useState(1)
  const total = items?.length ?? 0
  const pages = Math.max(1, Math.ceil(total / pageSize))
  useEffect(() => { if (page > pages) setPage(1) }, [page, pages])
  const pageItems = useMemo(() => items?.slice((page - 1) * pageSize, page * pageSize) ?? null, [items, page, pageSize])
  return { page, setPage, pages, total, pageItems, pageSize }
}

export function Pager({ page, pages, total, pageSize, setPage }: { page: number; pages: number; total: number; pageSize: number; setPage: (p: number) => void }) {
  if (total <= pageSize) return null
  const from = (page - 1) * pageSize + 1
  const to = Math.min(total, page * pageSize)
  return (
    <div className="pager">
      <span>Showing <b style={{ color: 'var(--text)' }}>{from}–{to}</b> of {total}</span>
      <div className="pages">
        <button className="btn btn-sm" disabled={page === 1} onClick={() => setPage(page - 1)}><i className="ti ti-chevron-left" /> Previous</button>
        <span style={{ padding: '0 6px' }}>Page {page} of {pages}</span>
        <button className="btn btn-sm" disabled={page === pages} onClick={() => setPage(page + 1)}>Next <i className="ti ti-chevron-right" /></button>
      </div>
    </div>
  )
}

// ---------------------------------------------------------------------------
// Charts (plain HTML/CSS, no chart library)
// ---------------------------------------------------------------------------

export function HBarChart({ data, color }: { data: { label: string; value: number }[]; color?: string }) {
  const max = Math.max(1, ...data.map((d) => d.value))
  return (
    <div className="hbars">
      {data.map((d) => (
        <div className="hbar-row" key={d.label}>
          <span className="lbl" title={d.label}>{d.label}</span>
          <div className="hbar-track"><div style={{ width: `${(d.value / max) * 100}%`, background: color }} /></div>
          <span className="val">{d.value}</span>
        </div>
      ))}
    </div>
  )
}

export function VBarChart({ data, format }: { data: { label: string; value: number }[]; format?: (n: number) => string }) {
  const max = Math.max(1, ...data.map((d) => d.value))
  return (
    <div className="vbars">
      {data.map((d) => (
        <div className="vbar" key={d.label}>
          <div className="col" style={{ height: `${Math.max(3, (d.value / max) * 100)}%` }}>
            <span>{format ? format(d.value) : d.value}</span>
          </div>
          <small>{d.label}</small>
        </div>
      ))}
    </div>
  )
}

const DONUT_COLORS = ['#14213D', '#FF6B35', '#3b5bdb', '#12b76a', '#f79009', '#7a5af8', '#98a2b3', '#f04438', '#0ba5ec', '#d444f1', '#475467']

export function Donut({ data, size = 150 }: { data: { label: string; value: number }[]; size?: number }) {
  const total = data.reduce((s, d) => s + d.value, 0)
  const r = 15.9155
  let offset = 25
  return (
    <div className="donut-wrap">
      <svg width={size} height={size} viewBox="0 0 42 42" role="img" aria-label="Distribution chart">
        <circle cx="21" cy="21" r={r} fill="none" stroke="#f2f4f7" strokeWidth="5" />
        {total > 0 && data.map((d, i) => {
          const pct = (d.value / total) * 100
          const el = (
            <circle key={d.label} cx="21" cy="21" r={r} fill="none" stroke={DONUT_COLORS[i % DONUT_COLORS.length]} strokeWidth="5"
              strokeDasharray={`${pct} ${100 - pct}`} strokeDashoffset={offset} />
          )
          offset -= pct
          return el
        })}
        <text x="21" y="20.5" textAnchor="middle" style={{ fontSize: 7, fontWeight: 700, fill: '#171a21' }}>{total}</text>
        <text x="21" y="26" textAnchor="middle" style={{ fontSize: 3.2, fill: '#7c8595' }}>parcels</text>
      </svg>
      <div className="legend">
        {data.map((d, i) => (
          <div key={d.label}><i style={{ background: DONUT_COLORS[i % DONUT_COLORS.length] }} />{d.label}<b>{d.value}</b></div>
        ))}
      </div>
    </div>
  )
}
