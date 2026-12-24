import { useEffect, useRef, useState, type CSSProperties, type ElementType, type ReactNode } from 'react'

export const prefersReducedMotion = () =>
  typeof window !== 'undefined' && window.matchMedia?.('(prefers-reduced-motion: reduce)').matches

/** True once the element has scrolled into view. Never flips back, so animations don't replay. */
export function useInView<T extends Element>(threshold = 0.2) {
  const ref = useRef<T>(null)
  const [inView, setInView] = useState(false)
  useEffect(() => {
    const el = ref.current
    if (!el || inView) return
    if (prefersReducedMotion() || !('IntersectionObserver' in window)) { setInView(true); return }
    const io = new IntersectionObserver(([entry]) => {
      if (entry.isIntersecting) { setInView(true); io.disconnect() }
    }, { threshold, rootMargin: '0px 0px -8% 0px' })
    io.observe(el)
    return () => io.disconnect()
  }, [inView, threshold])
  return [ref, inView] as const
}

/** Fades and slides its content in the first time it enters the viewport. `delay` staggers siblings (ms). */
export function Reveal({ children, delay = 0, as: Tag = 'div', className = '', style }: {
  children: ReactNode; delay?: number; as?: ElementType; className?: string; style?: CSSProperties
}) {
  const [ref, inView] = useInView<HTMLElement>(0.15)
  return (
    <Tag ref={ref} className={`reveal ${inView ? 'in' : ''} ${className}`} style={{ ...style, '--d': `${delay}ms` } as CSSProperties}>
      {children}
    </Tag>
  )
}

/** Counts up to a known value once it's visible. Shows the final value immediately with reduced motion. */
export function CountUp({ value, format = (n) => String(Math.round(n)), duration = 1100 }: {
  value: number; format?: (n: number) => string; duration?: number
}) {
  const [ref, inView] = useInView<HTMLSpanElement>(0.6)
  const [shown, setShown] = useState(0)
  useEffect(() => {
    if (!inView) return
    if (prefersReducedMotion()) { setShown(value); return }
    let frame = 0
    const start = performance.now()
    const tick = (now: number) => {
      const t = Math.min(1, (now - start) / duration)
      setShown(value * (1 - Math.pow(1 - t, 3)))
      if (t < 1) frame = requestAnimationFrame(tick)
    }
    frame = requestAnimationFrame(tick)
    return () => cancelAnimationFrame(frame)
  }, [inView, value, duration])
  return <span ref={ref} style={{ fontVariantNumeric: 'tabular-nums' }}>{format(shown)}</span>
}
