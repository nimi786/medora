import { HttpClient } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { Me, Role } from './models';

/** Holds the signed-in user. The session itself lives in an HttpOnly cookie that JavaScript cannot read. */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  readonly user = signal<Me | null>(null);
  readonly role = computed<Role | null>(() => this.user()?.role ?? null);
  readonly isSignedIn = computed(() => this.user() !== null);

  /** Called once at start-up: obtains the XSRF-TOKEN cookie, then asks the API who is signed in (if anyone). */
  async init(): Promise<void> {
    await this.refreshAntiforgery();
    try {
      this.user.set(await firstValueFrom(this.http.get<Me>('/api/auth/me')));
    } catch {
      this.user.set(null);
    }
  }

  refreshAntiforgery(): Promise<unknown> {
    return firstValueFrom(this.http.get('/api/auth/antiforgery')).catch(() => undefined);
  }

  //login check++++++++++++++++++
  async login(email: string, password: string, rememberMe: boolean): Promise<Me> {
    const me = await firstValueFrom(
      this.http.post<Me>('/api/auth/login', { email, password, rememberMe }),
    );
    console.log(me, '++++++++++++login------------');
    this.user.set(me);
    return me;
  }

  async logout(): Promise<void> {
    try {
      await firstValueFrom(this.http.post('/api/auth/logout', {}));
    } catch {
      /* already signed out */
    }
    this.clear();
    await this.router.navigateByUrl('/login');
  }

  /** Local sign-out (e.g. after a 401 because the session expired or the account was deactivated). */
  clear(): void {
    this.user.set(null);
    void this.refreshAntiforgery();
  }

  homeFor(role: Role | null): string {
    switch (role) {
      case 'Doctor':
        return '/doctor/dashboard';
      case 'Admin':
        return '/admin/dashboard';
      case 'Patient':
        return '/patient/dashboard';
      default:
        return '/login';
    }
  }
}
