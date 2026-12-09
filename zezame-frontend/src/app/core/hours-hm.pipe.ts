import { Pipe, PipeTransform } from '@angular/core';
import { formatHoursHm } from './time-format';

/** Horas decimales de la API → «H:MM» (2.25 → «2:15»). */
@Pipe({ name: 'hm' })
export class HoursHmPipe implements PipeTransform {
  transform(hours: number | null | undefined): string {
    return formatHoursHm(hours);
  }
}
