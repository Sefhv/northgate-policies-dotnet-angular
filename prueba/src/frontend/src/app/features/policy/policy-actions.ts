import { PolicyHistory } from '../../core/models/api-models';

/**
 * R05-UI-4 / R03-UI-2 / R04-UI-5: why endorse and cancel are unavailable, or null when allowed
 * (status Active and no scheduled cancellation).
 */
export function policyChangeBlockedReason(policy: PolicyHistory): string | null {
  if (policy.status !== 'Active') return `Policy is ${policy.status}.`;
  if (policy.cancellationScheduled) return `Cancellation scheduled for ${policy.cancellationEffectiveDate}.`;
  return null;
}
