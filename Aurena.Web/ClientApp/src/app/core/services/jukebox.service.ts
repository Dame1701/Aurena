import {computed, effect, inject, Injectable, signal} from '@angular/core';
import {HttpClient, HttpErrorResponse} from '@angular/common/http';
import {firstValueFrom} from 'rxjs';
import {JukeboxState, JukeboxUser, JukeboxUserStatus} from '../models/models';
import {AuthService} from './auth.service';
import {SseService} from './sse.service';

@Injectable({providedIn: 'root'})
export class JukeboxService {
  readonly available = signal(false);
  // The search-result types the server reports as queueable (e.g. album tracks, retro tracks). Drives
  // the add-a-track search so it stays scoped to queueable tracks without the client naming the plugins.
  readonly trackTypes = signal<string[]>([]);
  readonly state = signal<JukeboxState | null>(null);
  readonly userStatus = signal<JukeboxUserStatus | null>(null);

  readonly nowPlaying = computed(() => this.state()?.nowPlaying ?? null);
  readonly queue = computed(() => this.state()?.queue ?? []);
  readonly isActive = computed(() => this.state()?.isActive ?? false);

  private http = inject(HttpClient);
  private auth = inject(AuthService);
  private signalr = inject(SseService);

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
      if (err instanceof HttpErrorResponse && err.status === 401) {
        if (!isRetry) {
          const refreshed = await this.auth.reAuth();
          if (refreshed) return this.addTrack(collectionId, trackId, true);
        }
        // reAuth failed or retry also got 401 — session is gone, force re-login
        this.auth.logout();
        return {success: false};
      }
      return {success: false, message: 'Could not add track — please try again'};
    }
  }

  async removeEntry(entryId: string): Promise<void> {
    try {
      await firstValueFrom(
        this.http.delete(`${this.baseUrl}/api/jukebox/entry/${entryId}`,
          {headers: this.auth.authHeaders()})
      );
      this.loadUserStatus();
    } catch (err: unknown) {
      if (err instanceof HttpErrorResponse && err.status === 401) {
        this.auth.logout();
      }
    }
  }

  activate(): void {
    this.http.post(`${this.baseUrl}/api/jukebox/activate`, null,
      {headers: this.auth.authHeaders()}).subscribe();
  }

  deactivate(): void {
    this.http.post(`${this.baseUrl}/api/jukebox/deactivate`, null,
      {headers: this.auth.authHeaders()}).subscribe();
  }

  private verifyTokenOnConnect(): void {
    if (!this.auth.token) return;
    this.http.get<JukeboxUser>(`${this.baseUrl}/api/jukebox/me`, {headers: this.auth.authHeaders()}).subscribe({
      error: (err: HttpErrorResponse) => {
        if (err.status === 401) this.auth.reAuth();
      }
    });
  }

  private checkAvailability(): void {
    this.http.get<{ available: boolean; trackTypes?: string[] }>(`${this.baseUrl}/api/jukebox/available`).subscribe({
      next: res => {
        this.available.set(true);
        this.trackTypes.set(res.trackTypes ?? []);
        this.loadState();
      },
      error: () => this.available.set(false)
    });
  }
}
