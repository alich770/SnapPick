import { useState, type FormEvent, type ReactNode } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { api, ApiError } from '../../api'
import { roleHome, useAuth } from '../../auth'
import { ErrorBox, useApi } from '../../components/common'
import { LocationPicker } from '../../components/maps'
import { Logo } from '../../components/PublicLayout'
import { Spinner, useToast } from '../../components/ui'
import { ROLE_LABELS, type AuthUser, type Role, type SortingCenter } from '../../types'

// Roles that can sign up and log in from the public site. Staff (admins, operations managers) use /admin/login instead.
type PublicRole = Exclude<Role, 'Admin' | 'OperationsManager'>

const ROLES: [PublicRole, string][] = [
  ['Client', 'user'],
  ['Agent', 'building-store'],
  ['Driver', 'truck'],
  ['SortingCenter', 'building-warehouse'],
]

function RoleTabs({ role, onChange }: { role: PublicRole; onChange: (r: PublicRole) => void }) {
  return (
    <div className="segmented" role="tablist" aria-label="Account type">
      {ROLES.map(([r, icon]) => (
        <button key={r} type="button" role="tab" aria-selected={role === r} className={role === r ? 'on' : ''} onClick={() => onChange(r)}>
          <i className={`ti ti-${icon}`} /> {ROLE_LABELS[r]}
        </button>
      ))}
    </div>
  )
}

function useRoleParam(): [PublicRole, (r: PublicRole) => void] {
  const [params, setParams] = useSearchParams()
  const fromUrl = params.get('role') as PublicRole | null
  const role = fromUrl && ROLES.some(([r]) => r === fromUrl) ? fromUrl : 'Client'
  return [role, (r) => setParams({ role: r }, { replace: true })]
}

const ASIDE: Record<'customer' | 'partner' | 'admin', { title: ReactNode; points: string[] }> = {
  customer: {
    title: <>Send and collect parcels <em>near you.</em></>,
    points: ['Fixed prices by parcel size', 'QR label and live tracking', 'PIN-protected pickup at shops and lockers'],
  },
  partner: {
    title: <>Run your part of the network <em>with ease.</em></>,
    points: ['Scan-based drop-off and pickup', 'Clear daily jobs for drivers', 'Capacity and returns under control'],
  },
  admin: {
    title: <>Snappick <em>operations</em> console.</>,
    points: ['Approvals, pricing, and settings', 'Exceptions, returns, and capacity', 'Reports and a full audit trail'],
  },
}

// Split-screen shell shared by the log-in, sign-up, and admin log-in pages.
function AuthShell({ aside, top, children }: { aside: keyof typeof ASIDE; top?: ReactNode; children: ReactNode }) {
  const a = ASIDE[aside]
  return (
    <div className="auth">
      <aside className="auth-aside">
        <Logo light />
        <h2>{a.title}</h2>
        <ul>{a.points.map((p) => <li key={p}><i className="ti ti-circle-check" />{p}</li>)}</ul>
        <span className="foot">© {new Date().getFullYear()} Snappick</span>
      </aside>
      <main className="auth-main">
        <div className="auth-top">{top}</div>
        {children}
      </main>
    </div>
  )
}

// One email and password; the account type is found by the server. Staff use /admin/login.
export function LoginPage({ admin = false }: { admin?: boolean }) {
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [showPw, setShowPw] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  // Only when one email has several account types (older accounts): which one to open.
  const [choices, setChoices] = useState<{ role: Role; name: string }[] | null>(null)
  const { login } = useAuth()
  const toast = useToast()
  const navigate = useNavigate()

  const signIn = async (role?: Role) => {
    setBusy(true)
    setError(null)
    try {
      const user = await api<AuthUser>('/auth/login', { body: { email, password, role: admin ? 'Admin' : role } })
      login(user)
      toast.success(`Welcome back, ${user.name.split(' ')[0]}`)
      navigate(roleHome(user.role))
    } catch (err) {
      const e = err as ApiError
      if (e.status === 409 && Array.isArray(e.data?.choices)) setChoices(e.data.choices as { role: Role; name: string }[])
      else setError(e.message)
    } finally {
      setBusy(false)
    }
  }
  const submit = (e: FormEvent) => { e.preventDefault(); setChoices(null); signIn() }

  return (
    <AuthShell
      aside={admin ? 'admin' : 'customer'}
      top={admin ? <Link to="/">Back to website</Link> : <span>New to Snappick? <Link to="/signup">Create an account</Link></span>}
    >
      <form className="auth-form" onSubmit={submit}>
        <div className="mobile-only" style={{ marginBottom: 24 }}><Logo /></div>
        {admin ? (
          <>
            <span className="badge navy" style={{ marginBottom: 14 }}><i className="ti ti-shield-lock" /> Staff only</span>
            <h1>Staff log in</h1>
            <p>For administrators and operations managers.</p>
          </>
        ) : (
          <>
            <h1>Welcome back</h1>
            <p>Log in with your email and password. Clients, pickup points, drivers and sorting centers all log in here.</p>
          </>
        )}
        <div style={{ height: 26 }} />
        <ErrorBox message={error} />
        {choices && (
          <div className="alert alert-info" role="status">
            <i className="ti ti-users" />
            <div>
              This email has more than one account. Which one do you want to open?
              <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', marginTop: 10 }}>
                {choices.map((c) => (
                  <button key={c.role} type="button" className="btn btn-sm" disabled={busy} onClick={() => signIn(c.role)}>
                    {ROLE_LABELS[c.role]} · {c.name}
                  </button>
                ))}
              </div>
            </div>
          </div>
        )}
        <div className="field">
          <label htmlFor="email">Email</label>
          <div className="input-icon">
            <i className="ti ti-mail" />
            <input id="email" type="email" autoComplete="email" required placeholder="name@example.com" value={email} onChange={(e) => { setEmail(e.target.value); setChoices(null) }} />
          </div>
        </div>
        <div className="field">
          <label htmlFor="password">Password</label>
          <div className="input-icon" style={{ position: 'relative' }}>
            <i className="ti ti-lock" />
            <input id="password" type={showPw ? 'text' : 'password'} autoComplete="current-password" required value={password}
              onChange={(e) => { setPassword(e.target.value); setChoices(null) }} style={{ paddingRight: 44 }} />
            <button type="button" className="icon-btn" aria-label={showPw ? 'Hide password' : 'Show password'} onClick={() => setShowPw(!showPw)}
              style={{ position: 'absolute', right: 2, top: 1, width: 38, height: 38, fontSize: 17 }}>
              <i className={`ti ti-eye${showPw ? '-off' : ''}`} />
            </button>
          </div>
        </div>
        <button className="btn btn-primary btn-lg btn-block" disabled={busy} style={{ marginTop: 6 }}>
          {busy ? <><Spinner /> Logging in…</> : 'Log in'}
        </button>
      </form>
    </AuthShell>
  )
}

type Field = { name: string; label: string; type?: string; placeholder?: string; options?: [string, string][]; half?: boolean; icon?: string; help?: string }

const COMMON: Field[] = [
  { name: 'email', label: 'Email', type: 'email', placeholder: 'name@example.com', icon: 'mail' },
  { name: 'password', label: 'Password', type: 'password', placeholder: 'At least 8 characters', icon: 'lock', help: 'Use at least 8 characters.' },
]

const FORMS: Record<PublicRole, { endpoint: string; intro: string; fields: Field[] }> = {
  Client: {
    endpoint: 'client',
    intro: 'Send and receive parcels through pickup points.',
    fields: [
      { name: 'fullName', label: 'Full name', placeholder: 'Rami Haddad', icon: 'user', half: true },
      { name: 'phone', label: 'Phone', type: 'tel', placeholder: '+961 71 000 000', icon: 'phone', half: true },
      ...COMMON,
    ],
  },
  Agent: {
    endpoint: 'agent',
    intro: 'Register your shop or locker as a pickup point. Our team reviews every application.',
    fields: [
      { name: 'pointName', label: 'Pickup point name', placeholder: 'Hamra shop #12', icon: 'building-store' },
      { name: 'pointType', label: 'Type', options: [['Shop', 'Partner shop'], ['Branch', 'Snappick branch'], ['Locker', 'Locker']], half: true },
      { name: 'maxCapacity', label: 'Shelf capacity', type: 'number', placeholder: '60', half: true, help: 'Parcels you can hold at once.' },
      { name: 'contactPerson', label: 'Contact person', placeholder: 'Georges Nassar', icon: 'user', half: true },
      { name: 'phone', label: 'Phone', type: 'tel', placeholder: '+961 1 000 000', icon: 'phone', half: true },
      { name: 'openingHours', label: 'Opening hours', placeholder: 'Mon-Sat 08:00-20:00', icon: 'clock' },
      { name: 'address', label: 'Address', placeholder: 'Hamra street, building 4', half: true },
      { name: 'city', label: 'City', placeholder: 'Beirut', half: true },
      ...COMMON,
    ],
  },
  Driver: {
    endpoint: 'driver',
    intro: 'Apply to collect and deliver parcels. Our team reviews every application.',
    fields: [
      { name: 'fullName', label: 'Full name', placeholder: 'Karim Saad', icon: 'user', half: true },
      { name: 'phone', label: 'Phone', type: 'tel', placeholder: '+961 70 000 000', icon: 'phone', half: true },
      { name: 'sortingCenterId', label: 'Sorting center', options: [] },
      { name: 'licenseNumber', label: 'Driving license number', placeholder: 'LB-DRV-0002', half: true },
      { name: 'vehiclePlate', label: 'Vehicle plate', placeholder: 'B 223145', half: true },
      ...COMMON,
    ],
  },
  SortingCenter: {
    endpoint: 'sorting-center',
    intro: 'Register a sorting hub. Our team reviews every application.',
    fields: [
      { name: 'centerName', label: 'Center name', placeholder: 'Tripoli sorting hub', icon: 'building-warehouse' },
      { name: 'city', label: 'City', placeholder: 'Tripoli', half: true },
      { name: 'dailyCapacity', label: 'Daily capacity', type: 'number', placeholder: '2000', half: true, help: 'Parcels per day.' },
      { name: 'address', label: 'Address', placeholder: 'Port area, warehouse 3' },
      ...COMMON,
    ],
  },
}

const NUMERIC = ['maxCapacity', 'dailyCapacity', 'sortingCenterId']

export function SignupPage() {
  const [role, setRole] = useRoleParam()
  const [values, setValues] = useState<Record<string, string>>({ pointType: 'Shop' })
  const [error, setError] = useState<string | null>(null)
  const [done, setDone] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const { login } = useAuth()
  const toast = useToast()
  const navigate = useNavigate()
  const { data: centers } = useApi<SortingCenter[]>(role === 'Driver' ? '/sorting-centers' : null)

  const form = FORMS[role]
  const set = (name: string, value: string) => setValues((v) => ({ ...v, [name]: value }))
  const [location, setLocation] = useState<{ latitude: number | null; longitude: number | null }>({ latitude: null, longitude: null })
  const needsLocation = role === 'Agent' || role === 'SortingCenter'

  const submit = async (e: FormEvent) => {
    e.preventDefault()
    setBusy(true)
    setError(null)
    if (needsLocation && location.latitude == null) {
      setError('Click the map to show where you are, so customers and drivers can find you.')
      setBusy(false)
      return
    }
    const body: Record<string, string | number | null> = needsLocation ? { ...location } : {}
    for (const f of form.fields) {
      const raw = values[f.name] ?? (f.name === 'sortingCenterId' ? String(centers?.[0]?.sortingCenterId ?? '') : '')
      body[f.name] = NUMERIC.includes(f.name) ? Number(raw) : raw
    }
    try {
      const res = await api<{ message: string; requiresApproval: boolean; auth: AuthUser | null }>(`/auth/signup/${form.endpoint}`, { body })
      if (res.auth) {
        login(res.auth)
        toast.success('Welcome to Snappick', res.message === 'Account created.' ? undefined : res.message.replace(/^Account created\.\s*/, ''))
        navigate(roleHome(res.auth.role))
      } else {
        setDone(res.message)
      }
    } catch (err) {
      setError((err as Error).message)
    } finally {
      setBusy(false)
    }
  }

  if (done)
    return (
      <AuthShell aside="partner" top={<Link to="/">Back to website</Link>}>
        <div className="auth-form auth-done">
          <div className="big-ic"><i className="ti ti-hourglass" /></div>
          <h1>Application received</h1>
          <p>{done} You'll be able to log in as soon as it's approved.</p>
          <div style={{ display: 'flex', gap: 10, justifyContent: 'center', marginTop: 26 }}>
            <Link to="/login" className="btn btn-primary">Go to log in</Link>
            <Link to="/" className="btn">Back to website</Link>
          </div>
        </div>
      </AuthShell>
    )

  return (
    <AuthShell aside={role === 'Client' ? 'customer' : 'partner'} top={<span>Already have an account? <Link to="/login">Log in</Link></span>}>
      <form className="auth-form" onSubmit={submit}>
        <div className="mobile-only" style={{ marginBottom: 24 }}><Logo /></div>
        <h1>Create your account</h1>
        <p>Choose your account type to get the right form.</p>
        <RoleTabs role={role} onChange={(r) => { setRole(r); setError(null) }} />
        {role !== 'Client' && (
          <div className="alert alert-info"><i className="ti ti-info-circle" /><div>{form.intro}</div></div>
        )}
        <ErrorBox message={error} />
        <div className="form-grid">
          {form.fields.map((f) => (
            <div className={`field ${f.half ? '' : 'full'}`} key={f.name}>
              <label htmlFor={f.name}>{f.label}</label>
              {f.options ? (
                <select id={f.name} required value={values[f.name] ?? ''} onChange={(e) => set(f.name, e.target.value)}>
                  {f.name === 'sortingCenterId'
                    ? (centers ?? []).map((c) => <option key={c.sortingCenterId} value={c.sortingCenterId}>{c.centerName} · {c.city}</option>)
                    : f.options.map(([v, l]) => <option key={v} value={v}>{l}</option>)}
                </select>
              ) : (
                <div className={f.icon ? 'input-icon' : undefined}>
                  {f.icon && <i className={`ti ti-${f.icon}`} />}
                  <input
                    id={f.name} type={f.type ?? 'text'} required placeholder={f.placeholder}
                    minLength={f.type === 'password' ? 8 : undefined} min={f.type === 'number' ? 1 : undefined}
                    autoComplete={f.type === 'password' ? 'new-password' : f.type === 'email' ? 'email' : undefined}
                    value={values[f.name] ?? ''} onChange={(e) => set(f.name, e.target.value)}
                  />
                </div>
              )}
              {f.help && <span className="help">{f.help}</span>}
            </div>
          ))}
          {needsLocation && (
            <div className="field full">
              <label>Location on the map</label>
              <LocationPicker value={location} onChange={(latitude, longitude) => setLocation({ latitude, longitude })} />
              <span className="help">{location.latitude != null ? `Pinned at ${location.latitude}, ${location.longitude}. Drag the pin to adjust.` : 'Click the map where your point is.'}</span>
            </div>
          )}
        </div>
        <button className="btn btn-primary btn-lg btn-block" disabled={busy}>
          {busy ? <><Spinner /> Creating account…</> : role === 'Client' ? 'Create account' : 'Submit application'}
        </button>
      </form>
    </AuthShell>
  )
}
