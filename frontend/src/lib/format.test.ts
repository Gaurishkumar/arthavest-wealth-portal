import { describe, expect, it } from 'vitest';
import { fileSize, humanize, money, shortMoney, tenureText, timeAgo } from './format';
import { passwordRules } from './password';
import { patterns, strandPath } from './guilloche';

describe('format', () => {
  it('uses Indian digit grouping', () => expect(money(1234567)).toBe('₹12,34,567'));
  it('shortens to lakh and crore', () => {
    expect(shortMoney(50_000)).toBe('₹50,000');
    expect(shortMoney(2_500_000)).toBe('₹25 lakh');
    expect(shortMoney(100_000_000)).toBe('₹10 crore');
  });
  it('writes tenures in years when whole', () => {
    expect(tenureText(null)).toBe('No fixed term');
    expect(tenureText(12)).toBe('1 year');
    expect(tenureText(60)).toBe('5 years');
    expect(tenureText(18)).toBe('18 months');
  });
  it('turns enum names into words', () => expect(humanize('AwaitingCustomer')).toBe('Awaiting customer'));
  it('describes recent times', () => {
    const now = Date.parse('2026-11-25T10:00:00Z');
    expect(timeAgo('2026-11-25T09:59:50Z', now)).toBe('just now');
    expect(timeAgo('2026-11-25T09:30:00Z', now)).toBe('30 min ago');
    expect(timeAgo('2026-11-24T10:00:00Z', now)).toBe('1 d ago');
  });
  it('formats sizes', () => {
    expect(fileSize(10)).toBe('1 KB');
    expect(fileSize(2_621_440)).toBe('2.5 MB');
  });
  it('checks password rules like the server', () => {
    expect(passwordRules.every((r) => r.test('Arthavest#2026'))).toBe(true);
    expect(passwordRules.every((r) => r.test('arthavest2026'))).toBe(false);
  });
  it('draws closed, finite patterns', () => {
    for (const spec of Object.values(patterns)) {
      const path = strandPath(spec, 1);
      expect(path.endsWith('Z')).toBe(true);
      expect(path).not.toContain('NaN');
    }
  });
});
