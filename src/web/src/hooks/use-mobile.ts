import * as React from "react"

// Tailwind's md breakpoint, in rem as Tailwind writes it, so that this agrees with the md: classes that hide the
// sidebar also when the browser's default font size is not 16px.
const MOBILE_QUERY = "(width < 48rem)"

export function useIsMobile() {
  const [isMobile, setIsMobile] = React.useState<boolean | undefined>(undefined)

  React.useEffect(() => {
    const mql = window.matchMedia(MOBILE_QUERY)
    const onChange = () => {
      setIsMobile(mql.matches)
    }
    mql.addEventListener("change", onChange)
    setIsMobile(mql.matches)
    return () => mql.removeEventListener("change", onChange)
  }, [])

  return !!isMobile
}
