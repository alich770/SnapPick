import { useMemo, useState } from 'react'
import { Link, Navigate, useParams } from 'react-router-dom'
import { useAuth } from '../../auth'
import { CapacityBar, ErrorBox, formatDate, money, ParcelProgress, StatusPill, Timeline, useApi } from '../../components/common'
import { JourneyMap, PointsMap } from '../../components/maps'
import { EmptyState, SearchInput } from '../../components/ui'
import type { ParcelSize, PickupPoint, PricingRule, Tracking } from '../../types'
import { PriceGrid, TrackForm } from './Home'

function PageHero({ title, text, children }: { title: string; text: string; children?: React.ReactNode }) {
  return (
    <section className="page-hero">
      <div className="wrap">
        <h1>{title}</h1>
        <p>{text}</p>
        {children}
      </div>
    </section>
  )
}

export function TrackPage() {
  const { code } = useParams()
  const { data, error, loading } = useApi<Tracking>(code ? `/parcels/track/${encodeURIComponent(code)}` : null)

  return (
    <>
      <PageHero title="Track a parcel" text="Enter a tracking number to see where a parcel is. No account needed.">
        <div style={{ maxWidth: 620, marginTop: 24 }}><TrackForm initial={code ?? ''} large /></div>
      </PageHero>
      <div className="wrap page-body"><div style={{ maxWidth: 880 }}>
        {code && loading && <div className="card card-pad"><div className="skel" style={{ height: 24, width: 220 }} /><div className="skel" style={{ height: 60, marginTop: 24 }} /></div>}
        {!loading && <ErrorBox message={error} />}
        {!code && (
          <div className="card">
            <EmptyState icon="radar" title="Enter a tracking number" text="You'll find it on your shipping label and in your Snappick notifications. It starts with SP." />
          </div>
        )}
        {data && !loading && (
          <div className="card">
            <div className="card-head">
              <div>
                <p style={{ marginTop: 0 }}>Tracking number</p>
                <h2 className="mono" style={{ fontSize: 20 }}>{data.trackingNumber}</h2>
              </div>
              <StatusPill status={data.status} />
            </div>
            <div className="card-body" style={{ paddingTop: 28, paddingBottom: 28, borderBottom: '1px solid var(--border)' }}>
              <ParcelProgress status={data.status} />
              {data.currentLocation && <p className="muted" style={{ fontSize: 14, marginTop: 16, textAlign: 'center' }}><i className="ti ti-map-pin" /> {data.currentLocation}</p>}
            </div>
            <div className="card-body" style={{ borderBottom: '1px solid var(--border)' }}>
              <JourneyMap journey={data.journey} height={340} />
              <div className="map-legend">
                <span><i className="ti ti-package-import" /> Drop-off</span>
                <span><i className="ti ti-building-warehouse" style={{ color: '#7a5af8' }} /> Sorting hub</span>
                <span><i className="ti ti-building-store" /> Pickup point</span>
                <span><i className="ti ti-package" style={{ color: 'var(--orange)' }} /> Parcel now</span>
              </div>
            </div>
            <div className="card-body grid-2">
              <div>
                <h3 style={{ fontSize: 14, fontWeight: 600, marginBottom: 14 }}>Pickup point</h3>
                <div className="point-head">
                  <span className="point-ic"><i className="ti ti-map-pin" /></span>
                  <div>
                    <b>{data.pickupPoint}</b>
                    <div className="addr" style={{ fontSize: 13, color: 'var(--text-3)' }}>{data.pickupAddress}</div>
                  </div>
                </div>
                {data.pickupDeadline && data.status === 'ReadyForPickup' && (
                  <div className="alert alert-warn" style={{ marginTop: 18 }}>
                    <i className="ti ti-clock" />
                    <div>Collect before <b>{formatDate(data.pickupDeadline)}</b>. After that, it goes back to the sender.</div>
                  </div>
                )}
              </div>
              <div>
                <h3 style={{ fontSize: 14, fontWeight: 600, marginBottom: 14 }}>History</h3>
                <Timeline history={data.history} />
              </div>
            </div>
          </div>
        )}
      </div></div>
    </>
  )
}

// Search + filter + grid of pickup points. Used on the public site and inside the client dashboard.
export function PickupPointFinder() {
  const [search, setSearch] = useState('')
  const [type, setType] = useState<'all' | 'Shop' | 'Locker' | 'Branch'>('all')
  const [selected, setSelected] = useState<number | null>(null)
  const { data, error } = useApi<PickupPoint[]>('/pickup-points')

  const list = useMemo(() => {
    const q = search.trim().toLowerCase()
    return (data ?? []).filter((p) =>
      (type === 'all' || p.pointType === type) &&
      (!q || [p.pointName, p.city, p.address].some((v) => v.toLowerCase().includes(q))))
  }, [data, search, type])

  const filters = (
    <div style={{ display: 'flex', gap: 10, flexWrap: 'wrap', maxWidth: 720, marginBottom: 18 }}>
      <div style={{ flex: 1, minWidth: 220 }}><SearchInput value={search} onChange={setSearch} placeholder="Search by city, name, or street" /></div>
      <select className="input" style={{ width: 170 }} value={type} onChange={(e) => setType(e.target.value as typeof type)} aria-label="Point type">
        <option value="all">All types</option>
        <option value="Shop">Partner shops</option>
        <option value="Locker">Lockers</option>
        <option value="Branch">Branches</option>
      </select>
    </div>
  )

  const results = (
    <>
      <ErrorBox message={error} />
      {data && list.length > 0 && <div style={{ marginBottom: 18 }}><PointsMap points={list} selectedId={selected} onSelect={(p) => setSelected(p.agentId)} height={360} /></div>}
      {data && <p className="faint" style={{ fontSize: 13, marginBottom: 14 }}>{list.length} of {data.length} pickup points</p>}
      {!data ? (
        <div className="points">{[0, 1, 2, 3, 4, 5].map((i) => <div className="point" key={i}><div className="skel" style={{ height: 90 }} /></div>)}</div>
      ) : list.length === 0 ? (
        <div className="card"><EmptyState icon="map-pin-off" title="No pickup points found" text="Try another city or clear the filters." /></div>
      ) : (
        <div className="points">
          {list.map((p) => (
            <div className={`point ${selected === p.agentId ? 'on' : ''}`} key={p.agentId} role="button" tabIndex={0}
              onClick={() => setSelected(p.agentId)} onKeyDown={(e) => e.key === 'Enter' && setSelected(p.agentId)} style={{ cursor: 'pointer' }}>
              <div className="point-head">
                <span className="point-ic"><i className={`ti ti-${p.pointType === 'Locker' ? 'lock-square' : 'building-store'}`} /></span>
                <div style={{ minWidth: 0, flex: 1 }}>
                  <h3>{p.pointName}</h3>
                  <div className="addr">{p.address}, {p.city}</div>
                </div>
                <span className={`badge ${p.pointType === 'Locker' ? 'violet' : 'navy'}`}>{p.pointType}</span>
              </div>
              <CapacityBar used={p.currentLoad} max={p.maxCapacity} />
              <div className="faint" style={{ fontSize: 12.5, display: 'grid', gap: 4 }}>
                {p.openingHours && <span><i className="ti ti-clock" /> {p.openingHours}</span>}
                {p.phone && <span><i className="ti ti-phone" /> {p.phone}</span>}
                <span><i className="ti ti-calendar-time" /> Holds parcels {p.pointType === 'Locker' ? '7' : '14'} days</span>
              </div>
            </div>
          ))}
        </div>
      )}
    </>
  )

  return <>{filters}{results}</>
}

export function PickupPointsPage() {
  return (
    <>
      <PageHero title="Find a pickup point" text="Partner shops, branches, and lockers where you can drop off and collect parcels. Shops and branches hold parcels for 14 days, lockers for 7." />
      <div className="wrap page-body"><PickupPointFinder /></div>
    </>
  )
}

export function PricingPage() {
  const { data } = useApi<ParcelSize[]>('/parcel-sizes')
  const { data: services } = useApi<PricingRule[]>('/service-types')
  return (
    <>
      <PageHero title="Simple, size-based pricing" text="The size sets the base price, anywhere in the network. Choose how fast it travels, add insurance if you like, and pay online or in cash at drop-off." />
      <div className="wrap page-body">
        <PriceGrid services={data} />
        <div className="card" style={{ marginTop: 32 }}>
          <div className="card-head"><div><h2>Service types</h2><p>Applied on top of the size price. Weight above 1 kg is charged per kg.</p></div></div>
          <div className="table-wrap">
            <table className="table">
              <thead><tr><th>Service</th><th className="col-opt">What you get</th><th className="right">Price</th><th className="right">Per extra kg</th><th className="right">Delivery</th></tr></thead>
              <tbody>
                {(services ?? []).map((s) => (
                  <tr key={s.pricingRuleId}>
                    <td className="strong nowrap">{s.displayName}</td>
                    <td className="muted col-opt">{s.description}</td>
                    <td className="right nowrap">{s.priceMultiplier === 1 ? 'Size price' : `${s.priceMultiplier > 1 ? '+' : '−'}${Math.round(Math.abs(s.priceMultiplier - 1) * 100)}%`}</td>
                    <td className="right nowrap">{s.perKgRate > 0 ? money(s.perKgRate) : 'Included'}</td>
                    <td className="right nowrap">{s.deliveryDays} day{s.deliveryDays === 1 ? '' : 's'}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          {services?.[0] && <p className="help" style={{ padding: '14px 24px 20px' }}><i className="ti ti-shield-check" /> Optional insurance: {services[0].insuranceRatePercent}% of the declared value, minimum {money(services[0].minInsuranceFee)}.</p>}
        </div>
        <div className="grid-2" style={{ marginTop: 32 }}>
          {[
            ['qrcode', 'QR label included', 'Every booking comes with a printable label and a tracking number.'],
            ['shield-check', 'PIN-protected pickup', 'Parcels are handed over only with the recipient’s one-time code.'],
          ].map(([icon, t, d]) => (
            <div className="card card-pad" key={t} style={{ display: 'flex', gap: 14 }}>
              <span className="point-ic"><i className={`ti ti-${icon}`} /></span>
              <div><b>{t}</b><p className="muted" style={{ fontSize: 14, marginTop: 2 }}>{d}</p></div>
            </div>
          ))}
        </div>
        <div style={{ textAlign: 'center', marginTop: 36 }}>
          <Link to="/send" className="btn btn-primary btn-lg"><i className="ti ti-send" /> Send a parcel</Link>
        </div>
      </div>
    </>
  )
}

export function PartnersPage() {
  const items = [
    ['building-store', 'Pickup point', 'Shops and lockers', 'Receive drop-offs, hand parcels to recipients after a PIN check, and keep your shelf capacity under control.', 'Agent'],
    ['truck', 'Driver', 'Delivery staff', 'Collect parcels from drop-off points, bring them to the hub, and deliver them to pickup points on planned jobs.', 'Driver'],
    ['building-warehouse', 'Sorting center', 'Regional hubs', 'Receive parcels from drivers, sort them by destination, and dispatch delivery and return jobs to your drivers.', 'SortingCenter'],
  ]
  return (
    <>
      <PageHero title="Grow with Snappick" text="Join the network as a pickup point, driver, or sorting hub. Our team reviews every application before activating the account." />
      <div className="wrap page-body">
        <div className="steps3">
          {items.map(([icon, title, kicker, text, role]) => (
            <div className="step3" key={role} style={{ display: 'flex', flexDirection: 'column' }}>
              <span className="num">{kicker}</span>
              <div className="ic"><i className={`ti ti-${icon}`} /></div>
              <h3>{title}</h3>
              <p style={{ flex: 1 }}>{text}</p>
              <Link to={`/signup?role=${role}`} className="btn btn-primary" style={{ marginTop: 22, alignSelf: 'flex-start' }}>Apply now <i className="ti ti-arrow-right" /></Link>
            </div>
          ))}
        </div>
        <div className="partner-band">
          <img src="/images/courier.jpg" alt="A Snappick courier holding a branded parcel" loading="lazy" width={800} height={1200} />
          <div>
            <span className="kicker">Drive with Snappick</span>
            <h2>Clear jobs, every day</h2>
            <p>Drivers get their collections, hub transfers and deliveries in one list, record the parcel's condition at every hand-over, and report problems in two taps.</p>
            <Link to="/signup?role=Driver" className="btn btn-primary" style={{ marginTop: 18 }}>Apply as a driver <i className="ti ti-arrow-right" /></Link>
          </div>
        </div>
        <div className="alert alert-info" style={{ marginTop: 28, maxWidth: 720 }}>
          <i className="ti ti-info-circle" />
          <div>Applications are usually reviewed within one business day. You can log in as soon as an admin approves your account.</div>
        </div>
      </div>
    </>
  )
}

// "Send a parcel" in the header: clients go straight to the form, everyone else is asked to sign up.
export function SendEntry() {
  const { user } = useAuth()
  if (user?.role === 'Client') return <Navigate to="/client/send" replace />
  return (
    <>
      <PageHero title="Send a parcel" text="Book online in about a minute, then drop it off at the partner shop or locker you choose." />
      <div className="wrap page-body"><div style={{ maxWidth: 760 }}>
        <div className="card">
          <EmptyState icon="send" title="Create a free client account to start"
            text="You'll be able to book a shipment, print your QR label, and track it all the way to the pickup point."
            action={
              <div style={{ display: 'flex', gap: 10, justifyContent: 'center', marginTop: 18, flexWrap: 'wrap' }}>
                <Link to="/signup?role=Client" className="btn btn-primary">Create an account</Link>
                <Link to="/login" className="btn">I already have one</Link>
              </div>
            } />
        </div>
      </div></div>
    </>
  )
}
