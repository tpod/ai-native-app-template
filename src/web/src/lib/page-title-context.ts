import { createContext } from 'react'

/** Tells the shell what the open page is called. Pages use it through `usePageTitle`; the top bar shows it for a record. */
export const PageTitleContext = createContext<(title?: string) => void>(() => {})
