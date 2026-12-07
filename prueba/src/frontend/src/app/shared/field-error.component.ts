import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { AbstractControl } from '@angular/forms';

/**
 * Shows the message of a control's client or server error under its input (NFR2-6).
 * Eager change detection: reactive-form control state is not signal-based.
 */
@Component({
  selector: 'app-field-error',
  changeDetection: ChangeDetectionStrategy.Eager,
  template: `
    @if (message(); as text) {
      <p class="field-error" [id]="errorId()" role="alert">{{ text }}</p>
    }
  `,
})
export class FieldErrorComponent {
  readonly control = input.required<AbstractControl>();
  readonly label = input<string>('This field');
  readonly errorId = input<string>('');

  message(): string | null {
    const c = this.control();
    const errors = c.errors;
    if (!errors || !(c.touched || c.dirty || errors['server'])) return null;
    if (errors['server']) return String(errors['server']);
    if (errors['required']) return `${this.label()} is required.`;
    if (errors['maxlength']) return `${this.label()} must be at most ${errors['maxlength'].requiredLength} characters.`;
    if (errors['min']) return `${this.label()} must be at least ${errors['min'].min}.`;
    if (errors['max']) return `${this.label()} must be at most ${errors['max'].max}.`;
    return `${this.label()} is not valid.`;
  }
}
