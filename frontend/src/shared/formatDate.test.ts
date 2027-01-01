import { formatDate } from './formatDate'

describe('formatDate', () => {
  it('formats a date in Czech without leading zeros', () => {
    expect(formatDate('2027-01-04')).toBe('4. 1. 2027')
  })
})
