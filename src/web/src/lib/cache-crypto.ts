/** Encrypts what the browser stores. Without the key from the session, an entry shows its size and times only. */

export type Sealed = { iv: Uint8Array<ArrayBuffer>; data: ArrayBuffer }

export type Sealer = {
  /** The same for one user, access and data format. Says nothing about them. */
  owner: string
  /** What an entry is stored under, so that its name, which holds searches and record ids, stays secret too. */
  idOf(name: string): Promise<string>
  seal(id: string, value: unknown): Promise<Sealed>
  /** Rejects when the data was changed, belongs to another id, or was sealed with another key. */
  open(id: string, sealed: Sealed): Promise<unknown>
}

/** The length AES-GCM is made for. Random, and never used twice with one key. */
const IV_BYTES = 12

const encoder = new TextEncoder()
const decoder = new TextDecoder()

const toBase64 = (bytes: ArrayBuffer) => btoa(String.fromCharCode(...new Uint8Array(bytes)))

/**
 * @param cacheKey 32 bytes as Base64, from the session.
 * @param format Says which code wrote the data. Data of another format is never found.
 */
export async function createSealer(cacheKey: string, format: string): Promise<Sealer> {
  const { subtle } = crypto
  const bytes = Uint8Array.from(atob(cacheKey), (char) => char.charCodeAt(0))
  const secret = await subtle.importKey('raw', bytes, 'HKDF', false, ['deriveKey'])
  // The secret is random already, so HKDF needs no salt.
  const derivation = (use: string) => ({ name: 'HKDF', hash: 'SHA-256', salt: new Uint8Array(), info: encoder.encode(use) })
  const [dataKey, nameKey] = await Promise.all([
    subtle.deriveKey(derivation('data'), secret, { name: 'AES-GCM', length: 256 }, false, ['encrypt', 'decrypt']),
    subtle.deriveKey(derivation('names'), secret, { name: 'HMAC', hash: 'SHA-256', length: 256 }, false, ['sign']),
  ])
  const hide = async (text: string) => toBase64(await subtle.sign('HMAC', nameKey, encoder.encode(text)))
  // An entry that is moved to another id does not open.
  const gcm = (id: string, iv: Uint8Array<ArrayBuffer>) => ({ name: 'AES-GCM', iv, additionalData: encoder.encode(id) })

  return {
    owner: await hide(`owner:${format}`),
    idOf: (name) => hide(`${format}:${name}`),
    seal: async (id, value) => {
      const iv = crypto.getRandomValues(new Uint8Array(IV_BYTES))
      return { iv, data: await subtle.encrypt(gcm(id, iv), dataKey, encoder.encode(JSON.stringify(value))) }
    },
    open: async (id, { iv, data }) => JSON.parse(decoder.decode(await subtle.decrypt(gcm(id, iv), dataKey, data))),
  }
}
