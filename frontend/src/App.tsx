import { Component, lazy, Suspense, type ReactNode } from 'react'
import { BrowserRouter, Link, Route, Routes } from 'react-router-dom'
import { AuthProvider, RequireRole } from './auth'
import AppLayout from './components/AppLayout'
import PublicLayout from './components/PublicLayout'
import { ConfirmProvider, PageHeader, Spinner, ToastProvider } from './components/ui'
import Home from './pages/public/Home'
import type { Role } from './types'

// Pages load on demand so visitors to the public site don't download the staff consoles (and their map / scanner code).
const Auth = () => import('./pages/public/AuthPages')
const Pub = () => import('./pages/public/PublicPages')
const Client = () => import('./pages/client/ClientPages')
const Staff = () => import('./pages/staff/OperationsPages')
const Admin = () => import('./pages/admin/AdminPages')

const LoginPage = lazy(() => Auth().then((m) => ({ default: m.LoginPage })))
const StaffLoginPage = lazy(() => Auth().then((m) => ({ default: () => <m.LoginPage admin /> })))
const SignupPage = lazy(() => Auth().then((m) => ({ default: m.SignupPage })))
const TrackPage = lazy(() => Pub().then((m) => ({ default: m.TrackPage })))
const PickupPointsPage = lazy(() => Pub().then((m) => ({ default: m.PickupPointsPage })))
const PricingPage = lazy(() => Pub().then((m) => ({ default: m.PricingPage })))
const PartnersPage = lazy(() => Pub().then((m) => ({ default: m.PartnersPage })))
const SendEntry = lazy(() => Pub().then((m) => ({ default: m.SendEntry })))
const ClientPickupPoints = lazy(() => Pub().then((m) => ({
  default: () => <><PageHeader title="Pickup points" description="Partner shops, branches and lockers, with their free space right now." /><m.PickupPointFinder /></>,
})))

const ClientHome = lazy(() => Client().then((m) => ({ default: m.ClientHome })))
const SendParcel = lazy(() => Client().then((m) => ({ default: m.SendParcel })))
const Shipments = lazy(() => Client().then((m) => ({ default: m.Shipments })))
const ParcelDetailPage = lazy(() => Client().then((m) => ({ default: m.ParcelDetailPage })))
const Notifications = lazy(() => Client().then((m) => ({ default: m.Notifications })))
const Payments = lazy(() => Client().then((m) => ({ default: m.Payments })))

const AgentHome = lazy(() => Staff().then((m) => ({ default: m.AgentHome })))
const AgentDropoff = lazy(() => Staff().then((m) => ({ default: m.AgentDropoff })))
const AgentReceive = lazy(() => Staff().then((m) => ({ default: m.AgentReceive })))
const AgentPickup = lazy(() => Staff().then((m) => ({ default: m.AgentPickup })))
const AgentParcels = lazy(() => Staff().then((m) => ({ default: m.AgentParcels })))
const AgentReport = lazy(() => Staff().then((m) => ({ default: m.AgentReport })))
const DriverHome = lazy(() => Staff().then((m) => ({ default: m.DriverHome })))
const DriverHistory = lazy(() => Staff().then((m) => ({ default: m.DriverHistory })))
const SortingHome = lazy(() => Staff().then((m) => ({ default: m.SortingHome })))
const SortingTasks = lazy(() => Staff().then((m) => ({ default: m.SortingTasks })))
const OpsDispatch = lazy(() => Staff().then((m) => ({
  default: () => <>
    <PageHeader title="Driver dispatch" description="Assign any driver in the network to waiting parcels, including hub-to-hub transfers and returns." />
    <m.DispatchQueue network />
    <div style={{ height: 20 }} />
    <m.TransfersPage title="Open movements" description="Every scheduled and in-progress movement in the network." />
  </>,
})))

const AdminHome = lazy(() => Admin().then((m) => ({ default: m.AdminHome })))
const OpsHome = lazy(() => Admin().then((m) => ({ default: m.OpsHome })))
const AdminUsers = lazy(() => Admin().then((m) => ({ default: m.AdminUsers })))
const AllParcels = lazy(() => Admin().then((m) => ({ default: m.AllParcels })))
const ExceptionsPage = lazy(() => Admin().then((m) => ({ default: m.ExceptionsPage })))
const ReturnsPage = lazy(() => Admin().then((m) => ({ default: m.ReturnsPage })))
const PickupPointsAdmin = lazy(() => Admin().then((m) => ({ default: m.PickupPointsAdmin })))
const AdminPricing = lazy(() => Admin().then((m) => ({ default: m.AdminPricing })))
const AdminSettings = lazy(() => Admin().then((m) => ({ default: m.AdminSettings })))
const ReportsPage = lazy(() => Admin().then((m) => ({ default: m.ReportsPage })))
const AdminAudit = lazy(() => Admin().then((m) => ({ default: m.AdminAudit })))

const protectedArea = (role: Role) => (
  <RequireRole role={role}>
    <AppLayout />
  </RequireRole>
)

function PageLoading() {
  return <div className="page-loading" role="status" aria-label="Loading"><Spinner /></div>
}

function NotFound() {
  return (
    <section className="page-hero" style={{ minHeight: '60vh' }}>
      <div className="wrap">
        <span className="kicker">404</span>
        <h1>This page doesn't exist</h1>
        <p>The link may be old or mistyped. Track a parcel or head back to the home page.</p>
        <div className="hero-ctas" style={{ marginTop: 24 }}>
          <Link to="/" className="btn btn-primary btn-lg">Go home</Link>
          <Link to="/track" className="btn btn-lg"><i className="ti ti-radar" /> Track a parcel</Link>
        </div>
      </div>
    </section>
  )
}

// Shows a friendly screen instead of a blank page if a page crashes (or a new deployment removed an old chunk).
class ErrorBoundary extends Component<{ children: ReactNode }, { failed: boolean }> {
  state = { failed: false }
  static getDerivedStateFromError() { return { failed: true } }
  componentDidCatch(error: unknown) { console.error('Page error', error) }
  render() {
    if (!this.state.failed) return this.props.children
    return (
      <div className="page-loading" style={{ flexDirection: 'column', gap: 14, textAlign: 'center', padding: 24 }}>
        <i className="ti ti-mood-sad" style={{ fontSize: 40, color: 'var(--orange)' }} />
        <h1 style={{ fontSize: 20 }}>Something went wrong</h1>
        <p className="muted">Reload the page to try again. If it keeps happening, contact support.</p>
        <button className="btn btn-primary" onClick={() => window.location.reload()}>Reload</button>
      </div>
    )
  }
}

export default function App() {
  return (
    <AuthProvider>
      <ToastProvider>
        <ConfirmProvider>
          <BrowserRouter>
            <ErrorBoundary>
              <Suspense fallback={<PageLoading />}>
                <Routes>
                  {/* Public website: what visitors see first, with Log in / Sign up in the header */}
                  <Route element={<PublicLayout />}>
                    <Route path="/" element={<Home />} />
                    <Route path="/track" element={<TrackPage />} />
                    <Route path="/track/:code" element={<TrackPage />} />
                    <Route path="/pickup-points" element={<PickupPointsPage />} />
                    <Route path="/pricing" element={<PricingPage />} />
                    <Route path="/partners" element={<PartnersPage />} />
                    <Route path="/send" element={<SendEntry />} />
                    <Route path="*" element={<NotFound />} />
                  </Route>

                  {/* Full-screen auth pages. Staff log in at their own address, not on the public log-in page. */}
                  <Route path="/login" element={<LoginPage />} />
                  <Route path="/signup" element={<SignupPage />} />
                  <Route path="/admin/login" element={<StaffLoginPage />} />

                  {/* One area per role after logging in */}
                  <Route path="/client" element={protectedArea('Client')}>
                    <Route index element={<ClientHome />} />
                    <Route path="send" element={<SendParcel />} />
                    <Route path="shipments" element={<Shipments />} />
                    <Route path="parcels/:id" element={<ParcelDetailPage />} />
                    <Route path="notifications" element={<Notifications />} />
                    <Route path="payments" element={<Payments />} />
                    <Route path="pickup-points" element={<ClientPickupPoints />} />
                  </Route>
                  <Route path="/agent" element={protectedArea('Agent')}>
                    <Route index element={<AgentHome />} />
                    <Route path="dropoff" element={<AgentDropoff />} />
                    <Route path="receive" element={<AgentReceive />} />
                    <Route path="pickup" element={<AgentPickup />} />
                    <Route path="parcels" element={<AgentParcels />} />
                    <Route path="report" element={<AgentReport />} />
                  </Route>
                  <Route path="/driver" element={protectedArea('Driver')}>
                    <Route index element={<DriverHome />} />
                    <Route path="history" element={<DriverHistory />} />
                  </Route>
                  <Route path="/sorting" element={protectedArea('SortingCenter')}>
                    <Route index element={<SortingHome />} />
                    <Route path="tasks" element={<SortingTasks />} />
                  </Route>
                  <Route path="/ops" element={protectedArea('OperationsManager')}>
                    <Route index element={<OpsHome />} />
                    <Route path="exceptions" element={<ExceptionsPage />} />
                    <Route path="returns" element={<ReturnsPage />} />
                    <Route path="dispatch" element={<OpsDispatch />} />
                    <Route path="parcels" element={<AllParcels />} />
                    <Route path="pickup-points" element={<PickupPointsAdmin />} />
                    <Route path="reports" element={<ReportsPage />} />
                  </Route>
                  <Route path="/admin" element={protectedArea('Admin')}>
                    <Route index element={<AdminHome />} />
                    <Route path="users" element={<AdminUsers />} />
                    <Route path="pickup-points" element={<PickupPointsAdmin />} />
                    <Route path="parcels" element={<AllParcels />} />
                    <Route path="exceptions" element={<ExceptionsPage />} />
                    <Route path="pricing" element={<AdminPricing />} />
                    <Route path="settings" element={<AdminSettings />} />
                    <Route path="reports" element={<ReportsPage />} />
                    <Route path="audit" element={<AdminAudit />} />
                  </Route>
                </Routes>
              </Suspense>
            </ErrorBoundary>
          </BrowserRouter>
        </ConfirmProvider>
      </ToastProvider>
    </AuthProvider>
  )
}
