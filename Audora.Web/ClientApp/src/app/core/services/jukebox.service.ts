import {computed, effect, inject, Injectable, signal} from '@angular/core';
import {HttpClient, HttpErrorResponse} from '@angular/common/http';
import {firstValueFrom} from 'rxjs';
import {JukeboxState, JukeboxUser, JukeboxUserStatus} from '../models/models';
import {AuthService} from './auth.service';
import {SignalRService} from './signalr.service';

@Injectable({providedIn: 'root'})
export class JukeboxService {
  readonly available = signal(false);
  readonly state = signal<JukeboxState | null>(null);
  readonly userStatus = signal<JukeboxUserStatus | null>(null);

  readonly nowPlaying = computed(() => this.state()?.nowPlaying ?? null);
  readonly queue = computed(() => this.state()?.queue ?? []);
  readonly isActive = computed(() => this.state()?.isActive ?? false);

  private http = inject(HttpClient);
  private auth = inject(AuthService);
  private signalr = inject(SignalRService);

  constructor() {
    this.checkAvailability();

    effect(() => {
      const s = this.signalr.jukeboxQueueChanged();
      if (s !== null) this.state.set(s);
    });

    effect(() => {
      if (this.signalr.connectionStatus() === 'connected') {
        this.verifyTokenOnConnect();
      }
    });
  }

  private get baseUrl(): string {
    if (location.hostname === 'localhost' && location.port !== '8989') {
      return 'http://localhost:8989';
    }
    return '';
  }

  loadState(): void {
    this.http.get<JukeboxState>(`${this.baseUrl}/api/jukebox/state`).subscribe({
      next: s => this.state.set(s),
      error: () => {
      }
    });
  }

  loadUserStatus(): void {
    if (!this.auth.token) return;
    this.http.get<JukeboxUserStatus>(
      `${this.baseUrl}/api/jukebox/user/status`,
      {headers: this.auth.authHeaders()}
    ).subscribe({
      next: s => this.userStatus.set(s),
      error: () => {
      }
    });
  }

  async addTrack(collectionId: string, trackId: string, isRetry = false): Promise<{
    success: boolean;
    message?: string;
    cooldownRemainingSeconds?: number
  }> {
    try {
      const result = await firstValueFrom(
        this.http.post<{ success: boolean; message?: string; cooldownRemainingSeconds?: number }>(
          `${this.baseUrl}/api/jukebox/add`,
          {collectionId, trackId},
          {headers: this.auth.authHeaders()}
        )
      );
      if (result.success) this.loadUserStatus();
      return result;
    } catch (err: unknown) {
      if (!isRetry && err instanceof HttpErrorResponse && err.status === 401) {
        const refreshed = await this.auth.reAuth();
        if (refreshed) return this.addTrack(collectionId, trackId, true);
      }
      return {success: false, message: 'Could not add track — please try again'};
    }
  }

  private verifyTokenOnConnect(): void {
    if (!this.auth.token) return;
    this.http.get<JukeboxUser>(`${this.baseUrl}/api/jukebox/me`, {headers: this.auth.authHeaders()}).subscribe({
      error: (err: HttpErrorResponse) => {
        if (err.status === 401) this.auth.reAuth();
      }
    });
  }

  async removeEntry(entryId: string): Promise<void> {
    await firstValueFrom(
      this.http.delete(`${this.baseUrl}/api/jukebox/entry/${entryId}`,
        {headers: this.auth.authHeaders()})
    );
    this.loadUserStatus();
  }

  activate(): void {
    this.http.post(`${this.baseUrl}/api/jukebox/activate`, null,
      {headers: this.auth.authHeaders()}).subscribe();
  }

  deactivate(): void {
    this.http.post(`${this.baseUrl}/api/jukebox/deactivate`, null,
      {headers: this.auth.authHeaders()}).subscribe();
  }

  private checkAvailability(): void {
    this.http.get(`${this.baseUrl}/api/jukebox/available`).subscribe({
      next: () => {
        this.available.set(true);
        this.loadState();
      },
      error: () => this.available.set(false)
    });
  }
}
