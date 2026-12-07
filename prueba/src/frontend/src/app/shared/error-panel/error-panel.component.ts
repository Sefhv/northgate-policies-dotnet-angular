import { Component, computed, input } from '@angular/core';
import { ApiError } from '../../core/models/problem-details';
import { messageForError } from '../error-messages';

/** General error area: title, mapped message, extra messages and traceId (NFR2-5, NFR2-7). */
@Component({
  selector: 'app-error-panel',
  template: `
    @if (error(); as err) {
      <div class="error-panel" role="alert">
        <strong class="error-title">{{ title() }}</strong>
        <p>{{ message() }}</p>
        @for (extra of extraMessages(); track $index) {
          <p>{{ extra }}</p>
        }
        <ng-content />
        @if (traceId(); as ref) {
          <p class="trace">Reference: <code>{{ ref }}</code></p>
        }
      </div>
    }
  `,
})
export class ErrorPanelComponent {
  readonly error = input<ApiError | null>(null);
  readonly extraMessages = input<string[]>([]);

  readonly title = computed(() => {
    const err = this.error();
    if (!err) return '';
    if (err.kind === 'problem') return err.problem.title || 'Request rejected';
    return err.kind === 'network' ? 'Service unavailable' : 'Unexpected response';
  });

  readonly message = computed(() => {
    const err = this.error();
    return err ? messageForError(err) : '';
  });

  readonly traceId = computed(() => {
    const err = this.error();
    return err?.kind === 'problem' ? err.problem.traceId : null;
  });
}
