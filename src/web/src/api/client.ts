import createClient from 'openapi-fetch'
import type { paths } from './schema'

export const baseUrl: string = import.meta.env.VITE_API_BASE_URL ?? ''

export const api = createClient<paths>({ baseUrl })

/** Tells the Api that nobody is at the page, so the request does not extend the session. */
export const backgroundHeaders = { 'X-Background': '1' }
