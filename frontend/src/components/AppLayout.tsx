import { Suspense, useEffect, useRef, useState, type ReactNode } from 'react'
import { Link, NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom'
import { useAuth } from '../auth'
import { ROLE_LABELS, type Dashboard, type NotificationItem, type Role } from '../types'
import { initials, useApi } from './common'
import { LogoMark } from './PublicLayout'

type NavItem = { to: string; icon: string; label: string; badge?: 'notifications' }
type NavGroup = { label: string; items: NavItem[] }

// Sidebar menu for each role: the screens each user sees after logging in.
const NAV: Record<Role, NavGroup[]> = {
  Client: [
    { label: 'Overview', items: [{ to: '/client', icon: 'layout-dashboard', label: 'Dashboard' }] },
    { label: 'Shipping', items: [
      { to: '/client/send', icon: 'send', label: 'Send a parcel' },
      { to: '/client/shipments', icon: 'packages', label: 'My shipments' },
      { to: '/client/pickup-points', icon: 'map-pin', label: 'Pickup points' },
    ] },
    { label: 'Account', items: [
      { to: '/client/notifications', icon: 'bell', label: 'Notifications', badge: 'notifications' },
      { to: '/client/payments', icon: 'receipt', label: 'Payments' },
    ] },
  ],
  Agent: [
    { label: 'Overview', items: [{ to: '/agent', icon: 'layout-dashboard', label: 'Dashboard' }] },
    { label: 'Counter', items: [
      { to: '/agent/dropoff', icon: 'package-import', label: 'Receive drop-off' },
      { to: '/agent/receive', icon: 'truck-delivery', label: 'Receive from driver' },
      { to: '/agent/pickup', icon: 'hand-grab', label: 'Customer pickup' },
    ] },
    { label: 'Inventory', items: [
      { to: '/agent/parcels', icon: 'box', label: 'Parcels' },
      { to: '/agent/report', icon: 'alert-triangle', label: 'Report a problem' },
    ] },
  ],
  Driver: [
    { label: 'Overview', items: [{ to: '/driver', icon: 'route', label: 'Today’s jobs' }] },
    { label: 'Records', items: [{ to: '/driver/history', icon: 'history', label: 'Job history' }] },
  ],
  SortingCenter: [
    { label: 'Overview', items: [{ to: '/sorting', icon: 'layout-dashboard', label: 'Dispatch' }] },
    { label: 'Operations', items: [{ to: '/sorting/tasks', icon: 'arrows-exchange', label: 'Transfers' }] },
  ],
  OperationsManager: [
    { label: 'Overview', items: [{ to: '/ops', icon: 'layout-dashboard', label: 'Dashboard' }] },
    { label: 'Network', items: [
      { to: '/ops/exceptions', icon: 'alert-triangle', label: 'Exceptions' },
      { to: '/ops/returns', icon: 'arrow-back-up', label: 'Returns' },
      { to: '/ops/dispatch', icon: 'steering-wheel', label: 'Driver dispatch' },
      { to: '/ops/parcels', icon: 'packages', label: 'All parcels' },
      { to: '/ops/pickup-points', icon: 'building-store', label: 'Pickup points' },
    ] },
    { label: 'Insights', items: [{ to: '/ops/reports', icon: 'chart-bar', label: 'Reports' }] },
  ],
  Admin: [
    { label: 'Overview', items: [{ to: '/admin', icon: 'layout-dashboard', label: 'Dashboard' }] },
    { label: 'Management', items: [
      { to: '/admin/users', icon: 'users', label: 'Users and approvals' },
      { to: '/admin/pickup-points', icon: 'building-store', label: 'Pickup points' },
      { to: '/admin/parcels', icon: 'packages', label: 'All parcels' },
      { to: '/admin/exceptions', icon: 'alert-triangle', label: 'Exceptions' },
      { to: '/admin/pricing', icon: 'tag', label: 'Pricing' },
      { to: '/admin/settings', icon: 'settings', label: 'Settings' },
    ] },
    { label: 'Insights', items: [
      { to: '/admin/reports', icon: 'chart-bar', label: 'Reports' },
      { to: '/admin/audit', icon: 'file-search', label: 'Audit log' },
    ] },
  ],
}

// Page title shown in the top bar.
function usePageTitle(role: Role) {
  const { pathname } = useLocation()
  if (/\/parcels\/\d+$/.test(pathname)) return 'Parcel details'
  const items = NAV[role].flatMap((g) => g.items)
  return items.find((i) => i.to === pathname)?.label ?? items[0]!.label
}

function readCollapsed() {
  try { return localStorage.getItem('snappick.sidebar') === 'collapsed' } catch { return false }
}

export default function AppLayout() {
  const { user, logout } = useAuth()
  const navigate = useNavigate()
  const { pathname } = useLocation()
  const [collapsed, setCollapsed] = useState(readCollapsed)
  const [drawer, setDrawer] = useState(false)
  const [menu, setMenu] = useState(false)
  const menuRef = useRef<HTMLDivElement>(null)
  const isClient = user?.role === 'Client'
  const { data: notifications, reload: reloadNotifications } = useApi<NotificationItem[]>(isClient ? '/notifications' : null)
  const unread = notifications?.filter((n) => !n.isRead).length ?? 0

  useEffect(() => { setDrawer(false); setMenu(false); if (isClient) reloadNotifications() }, [pathname, isClient, reloadNotifications])
  useEffect(() => {
    if (!menu) return
    const close = (e: MouseEvent) => { if (!menuRef.current?.contains(e.target as Node)) setMenu(false) }
    const esc = (e: KeyboardEvent) => { if (e.key === 'Escape') setMenu(false) }
    document.addEventListener('mousedown', close)
    document.addEventListener('keydown', esc)
    return () => { document.removeEventListener('mousedown', close); document.removeEventListener('keydown', esc) }
  }, [menu])

  const title = usePageTitle(user?.role ?? 'Client')
  if (!user) return null

  const toggleCollapsed = () => {
    const next = !collapsed
    setCollapsed(next)
    try { localStorage.setItem('snappick.sidebar', next ? 'collapsed' : 'open') } catch { /* storage unavailable */ }
  }
  const signOut = () => { navigate('/'); logout() }

  return (
    <div className={`app ${collapsed ? 'collapsed' : ''} ${drawer ? 'drawer' : ''}`}>
      <aside className="sidebar" aria-label="Main navigation">
        <Link to="/" className="sb-brand" style={{ textDecoration: 'none' }} title="Snappick home">
          <LogoMark onDark />
          <span className="wordmark">Snap<span style={{ color: 'var(--orange)' }}>pick</span></span>
        </Link>
        <nav className="sb-nav">
          {NAV[user.role].map((group) => (
            <div className="sb-group" key={group.label}>
              <div className="sb-group-label">{group.label}</div>
              {group.items.map((item) => (
                <NavLink key={item.to} to={item.to} end className="sb-link" title={collapsed ? item.label : undefined}>
                  <i className={`ti ti-${item.icon}`} aria-hidden />
                  <span className="sb-label">{item.label}</span>
                  {item.badge === 'notifications' && unread > 0 && <span className="sb-count">{unread}</span>}
                </NavLink>
              ))}
            </div>
          ))}
        </nav>
        <div className="sb-foot">
          <div className="sb-user" title={collapsed ? `${user.name} · ${ROLE_LABELS[user.role]}` : undefined}>
            <span className="avatar">{initials(user.name)}</span>
            <span className="who"><b>{user.name}</b><span>{ROLE_LABELS[user.role]}</span></span>
          </div>
        </div>
      </aside>
      <div className="scrim" onClick={() => setDrawer(false)} />

      <div className="main-col">
        <header className="topbar">
          <button className="icon-btn mobile-only" aria-label="Open menu" onClick={() => setDrawer(true)}><i className="ti ti-menu-2" /></button>
          <button className="icon-btn desktop-only" aria-label={collapsed ? 'Expand sidebar' : 'Collapse sidebar'} onClick={toggleCollapsed}>
            <i className={`ti ti-layout-sidebar-left-${collapsed ? 'expand' : 'collapse'}`} />
          </button>
          <div className="crumb">
            <span className="desktop-only">{ROLE_LABELS[user.role]}</span>
            <i className="ti ti-chevron-right desktop-only" style={{ fontSize: 14 }} />
            <b>{title}</b>
          </div>
          <div className="spacer" />
          <Link to="/track" className="icon-btn" title="Track a parcel" aria-label="Track a parcel"><i className="ti ti-search" /></Link>
          {isClient && (
            <Link to="/client/notifications" className="icon-btn" aria-label={`Notifications${unread ? `, ${unread} unread` : ''}`}>
              <i className="ti ti-bell" />
              {unread > 0 && <span className="pip">{unread > 9 ? '9+' : unread}</span>}
            </Link>
          )}
          <div className="menu-wrap" ref={menuRef}>
            <button className="user-btn" aria-label="Account menu" aria-haspopup="menu" aria-expanded={menu} onClick={() => setMenu(!menu)}>
              <span className="avatar">{initials(user.name)}</span>
              <i className="ti ti-chevron-down" />
            </button>
            {menu && (
              <div className="menu" role="menu">
                <div className="menu-head">
                  <b>{user.name}</b>
                  <span>{user.email}</span>
                  <div style={{ marginTop: 8 }}><span className="badge navy">{ROLE_LABELS[user.role]}</span></div>
                </div>
                <Link to="/" className="menu-item" role="menuitem"><i className="ti ti-world" /> Public website</Link>
                <Link to="/track" className="menu-item" role="menuitem"><i className="ti ti-radar" /> Track a parcel</Link>
                <button className="menu-item danger" role="menuitem" onClick={signOut}><i className="ti ti-logout" /> Log out</button>
              </div>
            )}
          </div>
        </header>
        <main className="content" key={pathname}>
          <Suspense fallback={<div className="page-loading" role="status" aria-label="Loading"><span className="spinner" /></div>}><Outlet /></Suspense>
        </main>
      </div>
    </div>
  )
}

// Icons for the four headline numbers on each role's dashboard (same order as the API returns them).
const KPI_ICONS: Record<Role, string[]> = {
  Client: ['truck-delivery', 'package', 'circle-check', 'wallet'],
  Agent: ['box', 'truck-delivery', 'hand-grab', 'clock-exclamation'],
  Driver: ['list-check', 'package-export', 'truck', 'circle-check'],
  OperationsManager: ['truck', 'alert-triangle', 'arrow-back-up', 'building-store'],
  SortingCenter: ['building-warehouse', 'package-import', 'arrows-exchange', 'arrow-back-up'],
  Admin: ['packages', 'currency-dollar', 'building-store', 'user-check'],
}

const REFRESH_EVENT = 'snappick:dashboard-refresh'

/** Call after an action that changes the numbers on the dashboard header. */
export const refreshDashboard = () => window.dispatchEvent(new Event(REFRESH_EVENT))

// Title + four headline numbers at the top of each role's home screen.
export function DashboardHeader({ action, highlight = 1 }: { action?: ReactNode; highlight?: number }) {
  const { user } = useAuth()
  const { data, reload } = useApi<Dashboard>('/dashboard')
  useEffect(() => {
    window.addEventListener(REFRESH_EVENT, reload)
    return () => window.removeEventListener(REFRESH_EVENT, reload)
  }, [reload])
  const icons = KPI_ICONS[user?.role ?? 'Client']
  return (
    <>
      <div className="page-head">
        <div>
          {data ? <h1>{data.title}</h1> : <div className="skel" style={{ height: 28, width: 260 }} />}
          {data ? <p>{data.subtitle}</p> : <div className="skel" style={{ height: 14, width: 200, marginTop: 10 }} />}
        </div>
        {action && <div className="actions">{action}</div>}
      </div>
      <div className="kpis">
        {(data?.metrics ?? Array.from({ length: 4 }, () => null)).map((m, i) => (
          <div className={`kpi ${i === highlight ? 'accent' : ''}`} key={m?.label ?? i}>
            <div className="kpi-top">
              {m ? <span className="kpi-label">{m.label}</span> : <span className="skel" style={{ height: 12, width: 90 }} />}
              <span className="kpi-icon"><i className={`ti ti-${icons[i]}`} /></span>
            </div>
            {m ? <span className="kpi-value">{m.value}</span> : <span className="skel kpi-skel" />}
          </div>
        ))}
      </div>
    </>
  )
}
