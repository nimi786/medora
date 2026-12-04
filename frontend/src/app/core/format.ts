import { Pipe, PipeTransform } from '@angular/core';
import { formatDate } from '@angular/common';

/** All clinic-facing times are shown in Asia/Colombo (+05:30), whatever the browser's time zone is. */
export const CLINIC_TZ = '+0530';

export function clinicDate(value: string | Date | null | undefined, format = 'EEEE, d MMMM y'): string {
  return value ? formatDate(value, format, 'en-US', CLINIC_TZ) : '';
}

/** "YYYY-MM-DD" for a Date as seen in the clinic time zone. */
export function isoDay(d: Date): string { return formatDate(d, 'yyyy-MM-dd', 'en-US', CLINIC_TZ); }

export function todayIso(): string { return isoDay(new Date()); }

export function addDays(iso: string, days: number): string {
  const d = new Date(iso + 'T00:00:00+05:30');
  d.setUTCDate(d.getUTCDate() + days);
  return isoDay(d);
}

export function lkr(amount: number | null | undefined): string {
  return amount == null ? '' : 'LKR ' + amount.toLocaleString('en-US', { minimumFractionDigits: 0, maximumFractionDigits: 2 });
}

@Pipe({ name: 'clinic' })
export class ClinicDatePipe implements PipeTransform {
  transform(value: string | Date | null | undefined, format = 'EEEE, d MMMM y · hh:mm a'): string { return clinicDate(value, format); }
}

@Pipe({ name: 'lkr' })
export class LkrPipe implements PipeTransform {
  transform(value: number | null | undefined): string { return lkr(value); }
}

export function initials(name: string): string {
  return name.replace(/^Dr\.\s*/, '').split(/\s+/).filter(Boolean).map((p) => p[0]).join('').slice(0, 2).toUpperCase();
}

export function greeting(now = new Date()): string {
  const h = Number(formatDate(now, 'H', 'en-US', CLINIC_TZ));
  return h < 12 ? 'Good Morning' : h < 17 ? 'Good Afternoon' : 'Good Evening';
}

export const STATUS_LABEL: Record<string, string> = {
  Confirmed: 'Confirmed', CheckedIn: 'Checked in', Completed: 'Completed', Cancelled: 'Cancelled', NoShow: 'No-show',
};
