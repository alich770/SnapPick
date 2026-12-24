import { useEffect, useRef } from 'react'
import L from 'leaflet'
import 'leaflet/dist/leaflet.css'
import type { Journey, PickupPoint } from '../types'

// Maps: Leaflet with OpenStreetMap tiles (no API key). Set VITE_MAP_TILES / VITE_MAP_ATTRIBUTION at build time
// to use a commercial tile provider in production (OpenStreetMap's own servers are for light use).

const TILES: string = import.meta.env.VITE_MAP_TILES || 'https://tile.openstreetmap.org/{z}/{x}/{y}.png'
const ATTRIBUTION: string = import.meta.env.VITE_MAP_ATTRIBUTION || '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a> contributors'
const BEIRUT: L.LatLngTuple = [33.8938, 35.5018]

const reducedMotion = () => window.matchMedia?.('(prefers-reduced-motion: reduce)').matches ?? false

// Creates a Leaflet map on a div and removes it on unmount.
function useLeaflet(options: L.MapOptions = {}) {
  const el = useRef<HTMLDivElement>(null)
  const map = useRef<L.Map | null>(null)
  useEffect(() => {
    if (!el.current) return
    const m = L.map(el.current, { center: BEIRUT, zoom: 11, scrollWheelZoom: false, zoomAnimation: !reducedMotion(), ...options })
    L.tileLayer(TILES, { attribution: ATTRIBUTION, maxZoom: 19 }).addTo(m)
    map.current = m
    // The container can change size after first paint (cards, tabs); keep tiles aligned.
    const ro = new ResizeObserver(() => m.invalidateSize())
    ro.observe(el.current)
    return () => { ro.disconnect(); m.remove(); map.current = null }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [])
  return { el, map }
}

const pin = (kind: string, label: string) =>
  L.divIcon({
    className: '',
    html: `<span class="map-pin ${kind}" aria-label="${label}"><i class="ti ti-${kind === 'hub' ? 'building-warehouse' : kind === 'dropoff' ? 'package-import' : kind === 'parcel' ? 'package' : 'building-store'}"></i></span>`,
    iconSize: [34, 34],
    iconAnchor: [17, 17],
    popupAnchor: [0, -18],
  })

const escape = (s: string) => s.replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' })[c]!)

/** Parcel journey: drop-off → sorting hub → pickup point, with the parcel's current position. */
export function JourneyMap({ journey, height = 320 }: { journey: Journey; height?: number }) {
  const { el, map } = useLeaflet()

  useEffect(() => {
    const m = map.current
    if (!m) return
    const layer = L.layerGroup().addTo(m)
    const stops = journey.stops.filter((s) => s.latitude != null && s.longitude != null)
    const pts = stops.map((s) => [s.latitude!, s.longitude!] as L.LatLngTuple)

    // Travelled legs solid, remaining legs dashed.
    for (let i = 0; i < pts.length - 1; i++) {
      const done = stops[i + 1]!.reached
      L.polyline([pts[i]!, pts[i + 1]!], {
        color: done ? '#FF6B35' : '#14213D', weight: done ? 4 : 3, opacity: done ? 0.9 : 0.45, dashArray: done ? undefined : '6 8',
      }).addTo(layer)
    }
    stops.forEach((s, i) => {
      const kind = s.kind === 'SortingCenter' ? 'hub' : s.kind === 'DropOff' ? 'dropoff' : 'pickup'
      L.marker(pts[i]!, { icon: pin(`${kind}${s.reached ? ' reached' : ''}`, s.name), keyboard: false })
        .bindPopup(`<b>${escape(s.name)}</b><br><span>${escape(s.address)}</span>`)
        .addTo(layer)
    })
    if (journey.current) {
      const c = journey.current
      L.marker([c.latitude, c.longitude], { icon: pin(`parcel${c.moving ? ' moving' : ''}`, c.label), zIndexOffset: 1000 })
        .bindTooltip(escape(c.label), { direction: 'top', offset: [0, -16] })
        .addTo(layer)
    }
    if (pts.length > 1) m.fitBounds(L.latLngBounds(pts), { padding: [36, 36], maxZoom: 13 })
    else if (pts.length === 1) m.setView(pts[0]!, 13)
    return () => { layer.remove() }
  }, [journey, map])

  const hasCoords = journey.stops.some((s) => s.latitude != null)
  return (
    <div className="map-wrap" style={{ height }}>
      <div ref={el} className="map" role="region" aria-label="Map of the parcel's route" />
      {!hasCoords && <div className="map-empty">The pickup points on this route don't have a map location yet.</div>}
    </div>
  )
}

/** Pickup points on a map. Clicking a marker selects it. */
export function PointsMap({ points, selectedId, onSelect, height = 380 }: {
  points: PickupPoint[]
  selectedId?: number | null
  onSelect?: (p: PickupPoint) => void
  height?: number
}) {
  const { el, map } = useLeaflet()
  const markers = useRef(new Map<number, L.Marker>())
  const select = useRef(onSelect)
  select.current = onSelect

  useEffect(() => {
    const m = map.current
    if (!m) return
    const layer = L.layerGroup().addTo(m)
    markers.current.clear()
    const located = points.filter((p) => p.latitude != null && p.longitude != null)
    located.forEach((p) => {
      const full = p.currentLoad >= p.maxCapacity
      const marker = L.marker([p.latitude!, p.longitude!], { icon: pin(`pickup${full ? ' full' : ''}`, p.pointName) })
        .bindPopup(`<b>${escape(p.pointName)}</b><br>${escape(p.address)}, ${escape(p.city)}${p.openingHours ? `<br><small>${escape(p.openingHours)}</small>` : ''}<br><small>${full ? 'Full right now' : `${p.maxCapacity - p.currentLoad} free spaces`}</small>`)
        .on('click', () => select.current?.(p))
        .addTo(layer)
      markers.current.set(p.agentId, marker)
    })
    if (located.length > 1) m.fitBounds(L.latLngBounds(located.map((p) => [p.latitude!, p.longitude!] as L.LatLngTuple)), { padding: [30, 30], maxZoom: 13 })
    else if (located.length === 1) m.setView([located[0]!.latitude!, located[0]!.longitude!], 14)
    return () => { layer.remove() }
  }, [points, map])

  useEffect(() => {
    if (selectedId == null) return
    const marker = markers.current.get(selectedId)
    if (marker && map.current) {
      map.current.setView(marker.getLatLng(), Math.max(map.current.getZoom(), 13), { animate: !reducedMotion() })
      marker.openPopup()
    }
  }, [selectedId, map])

  return (
    <div className="map-wrap" style={{ height }}>
      <div ref={el} className="map" role="region" aria-label="Map of pickup points" />
    </div>
  )
}

/** Click the map (or drag the pin) to choose a location. */
export function LocationPicker({ value, onChange, height = 240 }: {
  value: { latitude: number | null; longitude: number | null }
  onChange: (lat: number, lng: number) => void
  height?: number
}) {
  const { el, map } = useLeaflet({ scrollWheelZoom: true })
  const marker = useRef<L.Marker | null>(null)
  const change = useRef(onChange)
  change.current = onChange

  useEffect(() => {
    const m = map.current
    if (!m) return
    const set = (ll: L.LatLng) => change.current(Number(ll.lat.toFixed(6)), Number(ll.lng.toFixed(6)))
    m.on('click', (e: L.LeafletMouseEvent) => set(e.latlng))
    return () => { m.off('click') }
  }, [map])

  useEffect(() => {
    const m = map.current
    if (!m) return
    if (value.latitude == null || value.longitude == null) { marker.current?.remove(); marker.current = null; return }
    const ll: L.LatLngTuple = [value.latitude, value.longitude]
    if (!marker.current) {
      marker.current = L.marker(ll, { icon: pin('pickup', 'Chosen location'), draggable: true })
        .on('dragend', () => { const p = marker.current!.getLatLng(); change.current(Number(p.lat.toFixed(6)), Number(p.lng.toFixed(6))) })
        .addTo(m)
      m.setView(ll, 15)
    } else marker.current.setLatLng(ll)
  }, [value.latitude, value.longitude, map])

  return (
    <div className="map-wrap" style={{ height }}>
      <div ref={el} className="map" role="region" aria-label="Choose the location on the map" />
    </div>
  )
}
