import { isDueSoon } from './isDueSoon'

describe('isDueSoon', () => {
  it.each([
    ['2026-12-20', true],
    ['2026-12-23', true],
    ['2026-12-26', true],
    ['2026-12-27', false],
    ['2027-01-01', false],
  ])('on 23 December evaluates %s as %s', (dueDate, expected) => {
    // Checked at both ends of the local day, the time must not matter.
    expect(isDueSoon(dueDate, new Date(2026, 11, 23, 0, 0))).toBe(expected)
    expect(isDueSoon(dueDate, new Date(2026, 11, 23, 23, 59))).toBe(expected)
  })
})
