import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Route, Router, Routes, provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { routes } from './app.routes';
import { AuthService } from './core/auth.service';
import { Role } from './core/models';
import { NAV } from './layout/nav-items';

@Component({ template: '<p>page</p>' })
class StubPage {}

/** The real route table (paths, guards, redirects) with every lazy page replaced by a stub, so no page code runs. */
function stubbed(list: Routes): Routes {
  return list.map((r): Route => ({
    ...r,
    ...(r.loadComponent ? { loadComponent: () => Promise.resolve(StubPage) } : {}),
    ...(r.children ? { children: stubbed(r.children) } : {}),
  }));
}

async function navigate(url: string, role?: Role): Promise<string> {
  TestBed.resetTestingModule(); // a fresh router and signed-in user for every navigation
  TestBed.configureTestingModule({ providers: [provideRouter(stubbed(routes)), provideHttpClient(), provideHttpClientTesting()] });
  if (role) TestBed.inject(AuthService).user.set({ id: '1', email: 'u@example.test', firstName: 'Test', lastName: 'User', role });
  const harness = await RouterTestingHarness.create();
  await harness.navigateByUrl(url);
  return TestBed.inject(Router).url;
}

describe('Admin routes (Receptionist renamed to Admin, decision D15)', () => {
  it('sends the Admin to /admin/dashboard after sign-in and from /admin', async () => {
    expect(await navigate('/admin', 'Admin')).toBe('/admin/dashboard');
  });

  it('redirects every former /reception URL to the matching /admin URL, keeping parameters', async () => {
    expect(await navigate('/reception', 'Admin')).toBe('/admin/dashboard');
    expect(await navigate('/reception/dashboard', 'Admin')).toBe('/admin/dashboard');
    expect(await navigate('/reception/patients?create=1', 'Admin')).toBe('/admin/patients?create=1');
    expect(await navigate('/reception/book/7?reschedule=12', 'Admin')).toBe('/admin/book/7?reschedule=12');
    expect(await navigate('/reception/doctors/3/schedule', 'Admin')).toBe('/admin/doctors/3/schedule');
    expect(await navigate('/reception/messages', 'Admin')).toBe('/admin/messages');
  });

  it('keeps the guards after a redirect: signed-out users go to sign-in, other roles to their own dashboard', async () => {
    expect(await navigate('/reception/dashboard')).toBe('/login?returnUrl=%2Fadmin%2Fdashboard');
    expect(await navigate('/admin/patients', 'Patient')).toBe('/patient/dashboard');
    expect(await navigate('/reception/patients', 'Doctor')).toBe('/doctor/dashboard');
  });

  it('has exactly three role menus and no links to the old /reception URLs', () => {
    expect(Object.keys(NAV).sort()).toEqual(['Admin', 'Doctor', 'Patient']);
    const links = Object.values(NAV).flat().map((n) => n.link);
    expect(links.filter((l) => l.startsWith('/reception'))).toEqual([]);
    expect(NAV.Admin.map((n) => n.link)).toContain('/admin/dashboard');
  });
});
