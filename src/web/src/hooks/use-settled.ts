import { useEffect, useState } from 'react'

/** The value once it has stopped changing for `delayMs`, so typing sends one request instead of one per key. */
export function useSettled<T>(value: T, delayMs = 300) {
  const [settled, setSettled] = useState(value)
  useEffect(() => {
    const timer = setTimeout(() => setSettled(value), delayMs)
    return () => clearTimeout(timer)
  }, [value, delayMs])
  return settled
}
