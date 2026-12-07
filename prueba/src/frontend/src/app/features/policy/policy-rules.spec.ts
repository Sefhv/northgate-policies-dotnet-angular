import { PolicyHistory } from '../../core/models/api-models';
import { describeReviewRule } from '../../shared/review-rule-text';
import { formatMoney } from '../../shared/money.pipe';
import { formatLondonTimestamp, todayInLondon } from '../../shared/dates';
import { cancellationModeText } from './cancel-form';
import { policyChangeBlockedReason } from './policy-actions';

const policy = (over: Partial<PolicyHistory>): PolicyHistory => ({
  policyNumber: 'NGC-2026-000123',
  businessName: 'Casa Lola',
  businessType: 'Restaurant',
  termStart: '2026-04-07',
  termEnd: '2027-04-06',
  status: 'Active',
  cancellationScheduled: false,
  cancellationEffectiveDate: null,
  insuredValue: 600000,
  annualPremium: 2244,
  premiumInForce: 2244,
  versions: [],
  movements: [],
  ...over,
});

describe('policy UI rules', () => {
  it('cancellation mode text: immediate today, scheduled later (R04-UI-2)', () => {
    expect(cancellationModeText('2026-10-07', '2026-10-07')).toBe('Immediate: the policy is cancelled today');
    expect(cancellationModeText('2026-10-14', '2026-10-07')).toBe(
      'Scheduled: the policy stays Active until 2026-10-14',
    );
  });

  it('endorse/cancel allowed only when Active and not scheduled (R05-UI-4)', () => {
    expect(policyChangeBlockedReason(policy({}))).toBeNull();
    expect(policyChangeBlockedReason(policy({ status: 'Cancelled' }))).toBe('Policy is Cancelled.');
    expect(
      policyChangeBlockedReason(policy({ cancellationScheduled: true, cancellationEffectiveDate: '2027-01-15' })),
    ).toBe('Cancellation scheduled for 2027-01-15.');
  });

  it('review rule in plain words (R07-UI-4)', () => {
    expect(describeReviewRule({ generalThreshold: 1000000, highRiskThreshold: 250000, highRiskBusinessTypes: [] })).toBe(
      'Review needed above 1,000,000.00.',
    );
  });

  it('money always has 2 decimals and keeps the sign', () => {
    expect(formatMoney(2244)).toBe('€2,244.00');
    expect(formatMoney(-598.36)).toBe('-€598.36');
  });

  it('dates use Europe/London', () => {
    expect(todayInLondon(new Date('2026-06-30T23:30:00Z'))).toBe('2026-07-01');
    expect(formatLondonTimestamp('2026-07-01T08:15:00Z')).toContain('09:15:00');
  });
});
