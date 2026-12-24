import { Suspense, useEffect, useState } from 'react'
import { Link, NavLink, Outlet, useLocation } from 'react-router-dom'
import { roleHome, useAuth } from '../auth'

// Brand mark: a map pin holding a parcel, with speed lines. Drawn from the Snappick logo.
// On dark surfaces the pin turns white so it stays visible.
export function LogoMark({ size = 36, onDark = false }: { size?: number; onDark?: boolean }) {
  const pin = onDark ? '#FFFFFF' : '#14213D'
  const hole = onDark ? '#14213D' : '#FFFFFF'
  return (
    <svg className="logo-mark" height={size} width={Math.round(size * 1.2)} viewBox="140 255 885 740" aria-hidden>
      <g fill="#FF6B35">
        <rect x="226" y="390" width="300" height="68" rx="34" />
        <rect x="148" y="502" width="278" height="68" rx="34" />
        <rect x="258" y="611" width="172" height="68" rx="34" />
      </g>
      <path d="M730 982 L507 728 A285 285 0 1 1 953 728 Z" fill={pin} stroke={pin} strokeWidth="14" strokeLinejoin="round" />
      <circle cx="730" cy="550" r="198" fill={hole} />
      <g fill="#FF6B35">
        <path d="M730 388 L858 458 L730 530 L603 458 Z" />
        <path d="M585 485 L715 557 L715 702 L585 630 Z" />
        <path d="M745 557 L876 485 L876 630 L745 702 Z" />
      </g>
    </svg>
  )
}

export function Logo({ light = false }: { light?: boolean }) {
  return (
    <Link to="/" className="logo" aria-label="Snappick home" style={light ? { color: '#fff' } : undefined}>
      <LogoMark onDark={light} />
      <span>Snap<span className="accent">pick</span></span>
    </Link>
  )
}

const LINKS: [string, string][] = [
  ['/track', 'Track'],
  ['/send', 'Send a parcel'],
  ['/pickup-points', 'Pickup points'],
  ['/pricing', 'Pricing'],
  ['/partners', 'Partners'],
]

// Header + footer for every public page.
export default function PublicLayout() {
  const { user } = useAuth()
  const [open, setOpen] = useState(false)
  const { pathname } = useLocation()
  useEffect(() => { setOpen(false); window.scrollTo(0, 0) }, [pathname])

  return (
    <div className="public-site">
      <header className="site-header">
        <div className="wrap">
          <Logo />
          <nav className={`site-nav ${open ? 'open' : ''}`} aria-label="Main">
            {LINKS.map(([to, label]) => <NavLink key={to} to={to}>{label}</NavLink>)}
          </nav>
          <div className="site-actions">
            {user ? (
              <Link to={roleHome(user.role)} className="btn btn-dark">
                <i className="ti ti-layout-dashboard" /> Dashboard
              </Link>
            ) : (
              <>
                <Link to="/login" className="btn btn-ghost">Log in</Link>
                <Link to="/signup" className="btn btn-primary">Sign up</Link>
              </>
            )}
          </div>
          <button className="icon-btn burger" aria-label={open ? 'Close menu' : 'Open menu'} aria-expanded={open} onClick={() => setOpen(!open)}>
            <i className={`ti ti-${open ? 'x' : 'menu-2'}`} />
          </button>
        </div>
      </header>
      <Suspense fallback={<div className="page-loading" role="status" aria-label="Loading"><span className="spinner" /></div>}><Outlet /></Suspense>
      <footer className="site-footer">
        <div className="wrap">
          <div className="foot-grid">
            <div>
              <Logo light />
              <p>Send and collect parcels at partner shops and lockers near you. Cheaper than home delivery, and no waiting at home.</p>
            </div>
            <div>
              <h4>Customers</h4>
              <Link to="/track">Track a parcel</Link>
              <Link to="/send">Send a parcel</Link>
              <Link to="/pickup-points">Find a pickup point</Link>
              <Link to="/pricing">Pricing</Link>
            </div>
            <div>
              <h4>Partners</h4>
              <Link to="/signup?role=Agent">Become a pickup point</Link>
              <Link to="/signup?role=Driver">Drive with us</Link>
              <Link to="/signup?role=SortingCenter">Register a hub</Link>
            </div>
            <div>
              <h4>Account</h4>
              <Link to="/login">Log in</Link>
              <Link to="/signup">Create an account</Link>
              <a href="/swagger" target="_blank" rel="noreferrer">API documentation</a>
            </div>
          </div>
          <div className="foot-bottom">
            <span>© {new Date().getFullYear()} Snappick. Pickup Point Parcel Delivery Management System.</span>
            <span>Omar Zebiane · Ali Chaanani · Peter Abboud</span>
          </div>
        </div>
      </footer>
    </div>
  )
}
