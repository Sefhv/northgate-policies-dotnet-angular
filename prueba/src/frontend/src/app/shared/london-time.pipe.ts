import { Pipe, PipeTransform } from '@angular/core';
import { formatLondonTimestamp } from './dates';

@Pipe({ name: 'londonTime' })
export class LondonTimePipe implements PipeTransform {
  transform(value: string | null | undefined): string {
    return formatLondonTimestamp(value);
  }
}
