import { ReviewRule } from '../core/models/api-models';

const amount = new Intl.NumberFormat('en-GB', { minimumFractionDigits: 2, maximumFractionDigits: 2 });

/** R07-UI-4: the current Review_Rule in plain words, built only from EP-10 values. */
export function describeReviewRule(rule: ReviewRule): string {
  const general = `Review needed above ${amount.format(rule.generalThreshold)}`;
  if (!rule.highRiskBusinessTypes?.length) return `${general}.`;
  return `${general}, or above ${amount.format(rule.highRiskThreshold)} for ${rule.highRiskBusinessTypes.join(', ')}.`;
}
