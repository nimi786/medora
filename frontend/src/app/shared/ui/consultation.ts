import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, computed, inject, input, linkedSignal, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { firstValueFrom } from 'rxjs';
import { NzButtonModule } from 'ng-zorro-antd/button';
import { NzInputModule } from 'ng-zorro-antd/input';
import { NzMessageService } from 'ng-zorro-antd/message';
import { NzModalModule } from 'ng-zorro-antd/modal';
import { NzPopconfirmModule } from 'ng-zorro-antd/popconfirm';
import { AuthService } from '../../core/auth.service';
import { ClinicDatePipe, clinicDate } from '../../core/format';
import { problemMessage } from '../../core/http';
import { Appointment, ConsultationType, JoinInfo, MeetingLinkInfo } from '../../core/models';
import { StatusTag } from './bits';
import { Icon } from './icon';

/*
 * Online video consultation UI (Requirement 4, decision D17, Option A: EXTERNAL Zoom links).
 * Medora never hosts, embeds or records video. The meeting link is never stored in the browser (no localStorage,
 * sessionStorage, logs or Appointment model): it exists only in memory while the doctor edits it or while the join
 * dialog is open. The backend is the final authority on who may join and when.
 */

export type JoinState = 'in-person' | 'waiting' | 'ready' | 'expired' | 'cancelled' | 'completed' | 'no-show';

type JoinFields = Pick<Appointment, 'consultationType' | 'status' | 'joinOpensAt' | 'joinClosesAt'>;

/** Client-side display state of an online consultation. Only for display: the join endpoint decides. */
export function joinState(a: JoinFields, now = Date.now()): JoinState {
  if (a.consultationType !== 'Online') return 'in-person';
  if (a.status === 'Cancelled') return 'cancelled';
  if (a.status === 'Completed') return 'completed';
  if (a.status === 'NoShow') return 'no-show';
  const opens = a.joinOpensAt ? Date.parse(a.joinOpensAt) : NaN;
  const closes = a.joinClosesAt ? Date.parse(a.joinClosesAt) : NaN;
  if (now < opens) return 'waiting';
  if (now > closes) return 'expired';
  return 'ready';
}

/** Turns a join error (409 ProblemDetails with code join_not_open | join_closed | no_link) into a clear sentence. */
export function joinErrorMessage(err: unknown, isDoctor: boolean): string {
  const body = err instanceof HttpErrorResponse && err.status === 409 ? err.error : null;
  switch (body?.code) {
    case 'join_not_open':
      return `It is too early to join. You can join from ${clinicDate(body.opensAt, 'EEEE, d MMMM y · hh:mm a')} (Sri Lanka time).`;
    case 'join_closed':
      return 'The time to join this consultation has passed.';
    case 'no_link':
      return isDoctor
        ? 'Add the Zoom meeting link for this appointment first.'
        : 'The doctor has not added the meeting link yet. Please try again shortly or contact the clinic.';
    default:
      return problemMessage(err);
  }
}

// ---------------------------------------------------------------- Consultation type badge
@Component({
  selector: 'm-consultation-type',
  imports: [Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `<span class="m-tag" [class.info]="online()" [class.neutral]="!online()">
    <m-icon [name]="online() ? 'video' : 'user'" [size]="14" />{{ online() ? 'Online' : 'In-person' }}</span>`,
  styles: `.m-tag { display: inline-flex; align-items: center; gap: 4px; vertical-align: middle; }`,
})
export class ConsultationTypeTag {
  readonly type = input.required<ConsultationType>();
  protected readonly online = computed(() => this.type() === 'Online');
}

// ---------------------------------------------------------------- Join (patient and doctor only)
@Component({
  selector: 'm-join-online',
  imports: [NzButtonModule, NzModalModule, ClinicDatePipe, StatusTag, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (state() !== 'in-person') {
      <div class="join">
        <p class="m-muted line" data-test="join-state">
          @switch (state()) {
            @case ('waiting') { Join opens {{ appointment().joinOpensAt | clinic: 'EEE d MMM, hh:mm a' }}. }
            @case ('ready') { You can join now (until {{ appointment().joinClosesAt | clinic: 'hh:mm a' }}). }
            @case ('expired') { The time to join has passed. }
            @case ('cancelled') { Cancelled: there is no meeting to join. }
            @case ('completed') { Online consultation completed. }
            @case ('no-show') { Marked as no-show. }
          }
          @if (open()) {
            @if (appointment().hasMeetingLink) { <span class="m-tag ok">Meeting link ready</span> }
            @else { <span class="m-tag warn">Waiting for the meeting link</span> }
          }
        </p>
        @if (open()) {
          <button nz-button [nzType]="state() === 'ready' ? 'primary' : 'default'" [nzLoading]="busy()" (click)="join()">
            <m-icon name="video" [size]="16" /> Join Online Consultation</button>
        }
        @if (error()) { <p class="m-error" role="alert">{{ error() }}</p> }
      </div>

      <nz-modal [nzVisible]="!!info()" nzTitle="Join online consultation" [nzFooter]="null" (nzOnCancel)="close()">
        <ng-container *nzModalContent>
          @if (info(); as i) {
            <p>{{ i.notice }}</p>
            <dl class="sum">
              <dt class="m-muted">Provider</dt><dd>{{ i.provider }}</dd>
              <dt class="m-muted">Join window</dt><dd>{{ i.opensAt | clinic: 'hh:mm a' }} – {{ i.closesAt | clinic: 'hh:mm a' }}</dd>
              <dt class="m-muted">Payment</dt><dd><m-status [value]="i.paymentStatus" /></dd>
            </dl>
            @if (i.paymentStatus === 'Pending') {
              <p class="m-muted">{{ isDoctor ? 'The patient has not paid yet. You can still hold the consultation; payment can be recorded later.'
                : 'Your payment is still pending. You can still join; please pay (simulated) from My Appointments.' }}</p>
            }
            <a nz-button nzType="primary" nzBlock class="open" [href]="i.url" target="_blank" rel="noopener noreferrer" (click)="opened()">
              Open Zoom meeting in a new tab</a>
            <p class="m-muted tip">Opening the link does not record attendance. If no tab opens, check that your browser allows new tabs for this site.</p>
          }
        </ng-container>
      </nz-modal>
    }`,
  styles: `
    :host { display: block; } .join { display: flex; flex-direction: column; gap: 8px; align-items: flex-start; }
    .line { margin: 0; display: flex; gap: 8px; align-items: center; flex-wrap: wrap; } .m-error { margin: 0; }
    .sum { display: grid; grid-template-columns: auto 1fr; gap: 8px 16px; margin: 12px 0; } dd { margin: 0; font-weight: 600; }
    .open { margin-top: 4px; } .tip { margin-top: 12px; }
  `,
})
export class JoinOnline {
  private readonly http = inject(HttpClient);
  readonly appointment = input.required<Appointment>();
  protected readonly isDoctor = inject(AuthService).role() === 'Doctor';
  private readonly now = signal(Date.now());
  protected readonly state = computed(() => joinState(this.appointment(), this.now()));
  /** Only confirmed consultations inside or before their window get a Join action; the server still decides. */
  protected readonly open = computed(() => this.state() === 'waiting' || this.state() === 'ready');
  protected readonly busy = signal(false);
  /**
   * What the error was about: the appointment, its status, time, link availability and join state. A join error is
   * only shown while this context is unchanged. Phase 6 fix: a "no link" error from an earlier attempt stayed on screen
   * after the doctor added the link ("Link added" + "Meeting link ready" + "Add the Zoom meeting link… first").
   * A genuine server error is still shown until something it was about changes, or the next attempt.
   */
  private readonly context = computed(() => {
    const a = this.appointment();
    return [a.id, a.status, a.startAt, a.hasMeetingLink, this.state()].join('|');
  });
  /** Reset to null whenever the context changes (linkedSignal), so an old error never returns. */
  protected readonly error = linkedSignal<string, string | null>({ source: this.context, computation: () => null });
  /** The join response, including the URL. Memory only; cleared as soon as the dialog closes. */
  protected readonly info = signal<JoinInfo | null>(null);

  constructor() {
    const timer = setInterval(() => this.now.set(Date.now()), 30_000);
    inject(DestroyRef).onDestroy(() => clearInterval(timer));
  }

  protected async join(): Promise<void> {
    this.busy.set(true); this.error.set(null);
    try { this.info.set(await firstValueFrom(this.http.post<JoinInfo>(`/api/appointments/${this.appointment().id}/join`, {}))); }
    catch (e) { this.error.set(joinErrorMessage(e, this.isDoctor)); }
    finally { this.busy.set(false); }
  }

  /** The new tab is opened by the browser from the user's own click on a real link (noopener, noreferrer), so pop-up
   *  blockers do not stop it. The URL is dropped from memory right after the click. */
  protected opened(): void { setTimeout(() => this.info.set(null)); }
  protected close(): void { this.info.set(null); }
}

// ---------------------------------------------------------------- Meeting link management (doctor and Admin)
@Component({
  selector: 'm-meeting-link',
  imports: [FormsModule, NzButtonModule, NzInputModule, NzPopconfirmModule, ClinicDatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="ml">
      <div class="row"><b>Zoom meeting link</b>
        @if (editable() && info(); as i) {
          @if (i.hasLink) { <span class="m-tag ok">Link added</span>
            <span class="m-muted">{{ i.host }}@if (i.updatedAt) { · updated {{ i.updatedAt | clinic: 'd MMM, hh:mm a' }} }</span> }
          @else { <span class="m-tag warn">No link yet</span> }
        }
      </div>
      @if (editable()) {
        <p class="m-muted">{{ isDoctor
          ? 'Create and host the meeting in your own Zoom account, then paste the participant invitation link here (for example https://zoom.us/j/…). Never paste your Zoom password, host key or host “start” link.'
          : 'Paste the participant invitation link supplied by the doctor. For privacy, a saved link is never shown to Admin; you can replace or remove it.' }}</p>
        <label class="m-label" [attr.for]="fieldId">Participant invitation link</label>
        <input nz-input [id]="fieldId" type="url" [(ngModel)]="url" placeholder="https://zoom.us/j/…" autocomplete="off" spellcheck="false" maxlength="500" />
        <div class="m-actions">
          <button nz-button nzType="primary" [nzLoading]="busy()" [disabled]="!url.trim()" (click)="save()">{{ info()?.hasLink ? 'Replace link' : 'Save link' }}</button>
          @if (info()?.hasLink) {
            <button nz-button class="m-btn-danger" nz-popconfirm nzPopconfirmTitle="Remove the meeting link? The patient will not be able to join until a new link is added."
                    (nzOnConfirm)="remove()">Remove link</button>
          }
        </div>
        @if (info()?.hasLink) {
          <p class="m-muted">If this appointment is rescheduled, the link is kept. Change the meeting time in Zoom, or replace the link if the invitation changed.</p>
        }
      } @else {
        <p class="m-muted">Meeting links can be managed only while the appointment is confirmed. The link is removed when the consultation is completed, cancelled or marked as no-show.</p>
      }
      @if (error()) { <p class="m-error" role="alert">{{ error() }}</p> }
    </div>`,
  styles: `
    :host { display: block; } .ml { display: flex; flex-direction: column; gap: 10px; }
    .row { display: flex; gap: 8px; align-items: center; flex-wrap: wrap; } p, .m-label { margin: 0; }
  `,
})
export class MeetingLinkManager implements OnInit {
  private readonly http = inject(HttpClient);
  private readonly msg = inject(NzMessageService);
  readonly appointment = input.required<Appointment>();
  /** Emits the new link availability (never the link) after a save or removal. */
  readonly changed = output<boolean>();
  protected readonly isDoctor = inject(AuthService).role() === 'Doctor';
  protected readonly fieldId = `meeting-link-${Math.random().toString(36).slice(2, 8)}`;
  protected readonly info = signal<MeetingLinkInfo | null>(null);
  protected readonly busy = signal(false);
  protected readonly editable = computed(() => this.appointment().status === 'Confirmed');
  /** As in JoinOnline: an error is shown only while the appointment it was about is unchanged (Phase 6). */
  private readonly context = computed(() => `${this.appointment().id}|${this.appointment().status}`);
  protected readonly error = linkedSignal<string, string | null>({ source: this.context, computation: () => null });
  protected url = '';

  async ngOnInit(): Promise<void> {
    try {
      const i = await firstValueFrom(this.http.get<MeetingLinkInfo>(this.endpoint()));
      this.info.set(i); this.url = this.isDoctor ? i.url ?? '' : '';
    } catch (e) { this.fail(e); }
  }

  protected async save(): Promise<void> {
    this.busy.set(true); this.error.set(null);
    try {
      const i = await firstValueFrom(this.http.put<MeetingLinkInfo>(this.endpoint(), { url: this.url.trim() }));
      this.info.set(i); this.url = this.isDoctor ? i.url ?? '' : '';
      this.changed.emit(true);
      this.msg.success('Meeting link saved. The patient has been notified (the link itself is not sent in notifications).');
    } catch (e) { this.fail(e); }
    finally { this.busy.set(false); }
  }

  protected async remove(): Promise<void> {
    this.error.set(null);
    try {
      await firstValueFrom(this.http.delete(this.endpoint()));
      this.info.set({ appointmentId: this.appointment().id, hasLink: false, host: null, updatedAt: null, url: null });
      this.url = '';
      this.changed.emit(false);
      this.msg.success('Meeting link removed.');
    } catch (e) { this.fail(e); }
  }

  private fail(e: unknown): void { this.error.set(problemMessage(e)); }

  private endpoint(): string { return `/api/appointments/${this.appointment().id}/meeting-link`; }
}
