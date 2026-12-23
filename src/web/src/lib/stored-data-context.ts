import { createContext } from 'react'

/** Whether the data inside comes from an earlier visit and was not read again yet. Set by `<QueryView>`. */
export const StoredDataContext = createContext(false)
