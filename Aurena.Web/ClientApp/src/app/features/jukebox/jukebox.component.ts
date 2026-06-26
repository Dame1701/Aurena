import {ChangeDetectionStrategy, Component, computed, effect, inject, OnInit, signal, untracked} from '@angular/core';
import {FormControl, ReactiveFormsModule} from '@angular/forms';
import {MatIconModule} from '@angular/material/icon';
import {debounceTime, distinctUntilChanged} from 'rxjs';
import {ConnectionBannerComponent} from '../../shared/connection-banner/connection-banner.component';
import {ApiService} from '../../core/services/api.service';
import {AuthService} from '../../core/services/auth.service';
import {JukeboxService} from '../../core/services/jukebox.service';
import {SearchService} from '../../core/services/search.service';
import {QueueEntryComponent} from './queue-entry/queue-entry.component';
import {RemoteSearchResult} from '../../core/models/models';

@Component({
  selector: 'app-jukebox',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    MatIconModule,
    ConnectionBannerComponent,
    QueueEntryComponent
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './jukebox.component.html',
  styleUrl: './jukebox.component.scss'
})
export class JukeboxComponent implements OnInit {
  protected auth = inject(AuthService);
  protected jukebox = inject(JukeboxService);
  protected search = inject(SearchService);
  protected nameControl = new FormControl('');
  protected emailControl = new FormControl('');
  protected searchControl = new FormControl('');
  protected loginError = signal<string | null>(null);
  protected loginBusy = signal(false);
  protected addFeedback = signal<string | null>(null);
  protected inCooldown = signal(false);
  protected cooldownRemaining = signal<number | null>(null);
  protected cooldownTotal = signal<number>(1);
  protected searchResults = computed(() => this.search.results());
  protected currentUserId = computed(() => this.auth.currentUser()?.userId ?? null);
  protected ringFraction = computed(() => {
    const r = this.cooldownRemaining();
    return r == null ? 0 : r / this.cooldownTotal();
  });
  private api = inject(ApiService);
  private cooldownTimer: ReturnType<typeof setInterval> | null = null;

  private readonly _cooldownSync = effect(() => {
    const status = this.jukebox.userStatus();
    if (status?.inCooldown && status.cooldownRemainingSeconds != null && !untracked(() => this.inCooldown())) {
      this.startCooldownCountdown(status.cooldownRemainingSeconds);
    }
  });

  ngOnInit(): void {
    const last = this.auth.lastUsed;
    if (last) {
      this.nameControl.setValue(last.name);
      if (last.email) this.emailControl.setValue(last.email);
    }

    if (this.auth.token) {
      this.jukebox.loadUserStatus();
    }

    this.searchControl.valueChanges.pipe(
      debounceTime(400),
      distinctUntilChanged()
    ).subscribe(q => {
      if (q && q.length >= 2) {
        // Scope to the queueable track types the server advertised (album tracks, retro tracks, …); fall
        // back to album tracks if the server didn't report any, preserving the original behaviour.
        const types = this.jukebox.trackTypes();
        this.search.search(q, types.length > 0 ? types : ['track']);
      } else {
        this.search.clear();
      }
    });

    effect(() => {
      this.jukebox.state();
      if (this.auth.token) this.jukebox.loadUserStatus();
    });
  }

  // ---- avatar helpers ----
  hue(name: string | null | undefined): number {
    const s = name ?? '';
    let h = 0;
    for (let i = 0; i < s.length; i++) h = (h * 31 + s.charCodeAt(i)) % 360;
    return h;
  }

  initial(name: string | null | undefined): string {
    return (name ?? '?').trim().charAt(0).toUpperCase() || '?';
  }

  artworkFor(collectionId: string | null | undefined): string | null {
    return collectionId ? this.api.artworkUrl(collectionId) : null;
  }

  async onLogin(): Promise<void> {
    const name = this.nameControl.value?.trim();
    if (!name) {
      this.loginError.set('Please enter your name');
      return;
    }
    this.loginBusy.set(true);
    this.loginError.set(null);
    try {
      await this.auth.login(name, this.emailControl.value?.trim() ?? '');
      this.jukebox.loadUserStatus();
    } catch {
      this.loginError.set('Could not connect — is Aurena running?');
    } finally {
      this.loginBusy.set(false);
    }
  }

  async onAddTrack(result: RemoteSearchResult): Promise<void> {
    if (!result.collectionId) return;
    this.clearCooldownTimer();
    this.addFeedback.set(null);
    const res = await this.jukebox.addTrack(result.collectionId, result.id);
    if (res.success) {
      this.searchControl.setValue('');
      this.search.clear();
      if (res.cooldownRemainingSeconds != null) {
        this.startCooldownCountdown(res.cooldownRemainingSeconds);
      }
    } else if (res.cooldownRemainingSeconds != null) {
      this.startCooldownCountdown(res.cooldownRemainingSeconds);
    } else if (res.message) {
      this.addFeedback.set(res.message);
      setTimeout(() => this.addFeedback.set(null), 5000);
    }
  }

  async onRemoveEntry(entryId: string): Promise<void> {
    await this.jukebox.removeEntry(entryId);
    this.clearCooldownTimer();
  }

  isOwnEntry(userId: string): boolean {
    return userId === this.currentUserId();
  }

  formatDuration(seconds: number | null): string {
    if (!seconds) return '';
    const m = Math.floor(seconds / 60);
    const s = Math.floor(seconds % 60);
    return `${m}:${s.toString().padStart(2, '0')}`;
  }

  private startCooldownCountdown(seconds: number): void {
    let remaining = seconds;
    this.inCooldown.set(true);
    this.cooldownTotal.set(seconds);
    this.cooldownRemaining.set(remaining);
    this.cooldownTimer = setInterval(() => {
      remaining--;
      if (remaining <= 0) {
        this.clearCooldownTimer();
      } else {
        this.cooldownRemaining.set(remaining);
      }
    }, 1000);
  }

  private clearCooldownTimer(): void {
    if (this.cooldownTimer !== null) {
      clearInterval(this.cooldownTimer);
      this.cooldownTimer = null;
    }
    this.inCooldown.set(false);
    this.cooldownRemaining.set(null);
    this.addFeedback.set(null);
  }
}
