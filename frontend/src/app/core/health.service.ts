import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';

export interface DatabaseHealth {
  canConnect: boolean;
  name: string | null;
  compatibilityLevel: number | null;
  serverVersion: string | null;
  pendingMigrations: number;
}

export interface HealthResponse {
  status: 'Healthy' | 'Degraded' | 'Unhealthy';
  service: string;
  clinicTime: string;
  timeZone: string;
  database: DatabaseHealth;
}

@Injectable({ providedIn: 'root' })
export class HealthService {
  private readonly http = inject(HttpClient);

  /** Relative URL: the dev server proxies /api to the backend (same origin). */
  check(): Observable<HealthResponse> {
    return this.http.get<HealthResponse>('/api/health');
  }
}
