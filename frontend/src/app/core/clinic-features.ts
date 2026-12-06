import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';

/** Public feature switches from GET /api/clinic/features (anonymous, read-only, no personal data). */
export interface ClinicFeatures {
  onlineConsultation: boolean;
  onlineJoinOpensMinutesBefore: number;
  onlineJoinClosesMinutesAfterEnd: number;
}

/**
 * Loads the clinic's public feature switches once per page load. `online()` is null while unknown (not loaded yet,
 * or the API could not be reached): callers then keep their normal behaviour, and the server still has the final say
 * (a disabled online booking is refused with 409 online_unavailable).
 */
@Injectable({ providedIn: 'root' })
export class ClinicFeaturesService {
  private readonly http = inject(HttpClient);
  private loading: Promise<void> | null = null;
  readonly online = signal<boolean | null>(null);

  load(): Promise<void> {
    this.loading ??= firstValueFrom(this.http.get<ClinicFeatures>('/api/clinic/features'))
      .then((f) => this.online.set(!!f.onlineConsultation))
      .catch(() => { this.loading = null; }); // unknown: try again on the next page that asks
    return this.loading;
  }
}
