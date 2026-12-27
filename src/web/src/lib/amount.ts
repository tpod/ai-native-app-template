const GROUPED = /^\d{1,3}(,\d{3})+(\.\d{1,2})?$/
const PLAIN = /^\d+(\.\d{1,2})?$/

/** The number in the text of an amount: "1,250.50" is 1250.5. Null when it is not an amount with at most two decimals. */
export function toAmount(text: string): number | null {
  const amount = text.trim()
  return GROUPED.test(amount) || PLAIN.test(amount) ? Number(amount.replaceAll(',', '')) : null
}

/** "£1,250.50", as the reader writes numbers. */
export const formatAmount = (amount: number | string) => Number(amount).toLocaleString(undefined, { style: 'currency', currency: 'GBP' })
