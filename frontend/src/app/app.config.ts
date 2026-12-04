import { provideHttpClient, withFetch, withInterceptors, withXsrfConfiguration } from '@angular/common/http';
import { ApplicationConfig, inject, provideAppInitializer, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideRouter, withComponentInputBinding } from '@angular/router';
import {
  CaretDownOutline, CaretUpOutline, CheckCircleFill, CheckOutline, CloseCircleFill, CloseOutline, DownOutline,
  ExclamationCircleFill, FilterFill, InfoCircleFill, InfoCircleOutline, LeftOutline, LoadingOutline, RightOutline, SearchOutline,
  DoubleLeftOutline, DoubleRightOutline,
} from '@ant-design/icons-angular/icons';
import { en_US, provideNzI18n } from 'ng-zorro-antd/i18n';
import { provideNzIcons } from 'ng-zorro-antd/icon';

import { routes } from './app.routes';
import { AuthService } from './core/auth.service';
import { apiInterceptor } from './core/http';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes, withComponentInputBinding()),
    // Same-origin requests via the dev proxy. Angular reads the XSRF-TOKEN cookie and sends X-XSRF-TOKEN,
    // which the API validates server-side on every state-changing request (decision D3).
    provideHttpClient(
      withFetch(),
      withXsrfConfiguration({ cookieName: 'XSRF-TOKEN', headerName: 'X-XSRF-TOKEN' }),
      withInterceptors([apiInterceptor]),
    ),
    // Restore the session (if any) before the first route is evaluated, so guards know the user's role.
    provideAppInitializer(() => inject(AuthService).init()),
    provideNzI18n(en_US),
    // Icons used internally by NG-ZORRO components are registered statically, so nothing is fetched at runtime (offline demo).
    provideNzIcons([
      CloseOutline, InfoCircleFill, InfoCircleOutline, CheckCircleFill, ExclamationCircleFill, CloseCircleFill, DownOutline,
      CheckOutline, SearchOutline, LoadingOutline, LeftOutline, RightOutline, CaretUpOutline, CaretDownOutline, FilterFill,
      DoubleLeftOutline, DoubleRightOutline,
    ]),
  ],
};
