import { expect, it } from 'vitest'
import { formatAmount, toAmount } from './amount'

it.each([
  ['420', 420],
  [' 1,250.50 ', 1250.5],
  ['10,000', 10000],
  ['0.5', 0.5],
])('reads %j', (text, amount) => expect(toAmount(text)).toBe(amount))

// A decimal comma must not turn 1.50 into 150.
it.each(['', '1,50', '1.234', '-5', '£5', 'five', '1e3'])('is null for %j', (text) => expect(toAmount(text)).toBeNull())

// Each language has its own separators, and its own way to write pounds.
it('writes an amount in pounds, with pence', () => {
  expect(formatAmount(1250.5)).toMatch(/£|GBP/)
  expect(formatAmount(1250.5)).toMatch(/1.?250.50/)
})
