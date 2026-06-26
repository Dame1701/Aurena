import {ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked} from '@angular/core';
import {MatIconModule} from '@angular/material/icon';
import {ConnectionBannerComponent} from '../../shared/connection-banner/connection-banner.component';
import {ApiService} from '../../core/services/api.service';
import {PlaybackService} from '../../core/services/playback.service';
import {TrackListComponent} from './track-list/track-list.component';
import {TrackDto} from '../../core/models/models';

@Component({
  selector: 'app-player',
  standalone: true,
  imports: [
    MatIconModule,
    ConnectionBannerComponent,
    TrackListComponent
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './player.component.html',
  styleUrl: './player.component.css'
})
export class PlayerComponent {
  protected playback = inject(PlaybackService);
  protected collectionName = computed(() => this.playback.playbackState().collectionName ?? 'Nothing playing');
  protected artist = computed(() => this.playback.playbackState().artist ?? '');
  protected trackName = computed(() => this.playback.playbackState().trackName ?? '');
  protected tracks = computed(() => this.playback.currentCollection()?.tracks ?? []);
  protected artworkError = signal(false);
  protected liked = signal(false);
  // position() is 0–100 (percentage), duration() is in seconds
  protected position = computed(() => this.playback.position()?.position ?? 0);
  protected duration = computed(() => this.playback.position()?.durationSeconds ?? this.playback.playbackState().durationSeconds ?? 0);
  protected positionSeconds = computed(() => this.position() / 100 * this.duration());
  // displayPosition drives the seek bar (0–100). While seeking we write to it directly.
  protected displayPosition = signal(0);
  private api = inject(ApiService);

  protected artworkUrl = computed(() => {
    const collection = this.playback.currentCollection();
    if (!collection) return null;
    return this.api.artworkUrl(collection.id);
  });
  private _seeking = signal(false);
  private _seekAcknowledged = false;

  constructor() {
    effect(() => {
      this.artworkUrl(); // track dependency
      untracked(() => this.artworkError.set(false));
    });

    effect(() => {
      const pos = this.position();
      untracked(() => {
        if (!this._seeking()) {
          this.displayPosition.set(pos);
        } else if (this._seekAcknowledged) {
          this._seekAcknowledged = false;
          this._seeking.set(false);
          this.displayPosition.set(pos);
        }
      });
    });
  }

  seekDown(e: PointerEvent): void {
    (e.currentTarget as HTMLElement).setPointerCapture(e.pointerId);
    this.onSeekStart();
    this.displayPosition.set(this.fracFrom(e));
  }

  seekMove(e: PointerEvent): void {
    if (this._seeking()) this.displayPosition.set(this.fracFrom(e));
  }

  seekUp(e: PointerEvent): void {
    if (!this._seeking()) return;
    this.onSeekEnd(this.fracFrom(e));
  }

  // ---- custom volume bar ----
  volDown(e: PointerEvent): void {
    (e.currentTarget as HTMLElement).setPointerCapture(e.pointerId);
    this.playback.setVolume(this.fracFrom(e));
  }

  volMove(e: PointerEvent): void {
    if ((e.buttons & 1) === 1) this.playback.setVolume(this.fracFrom(e));
  }

  volUp(e: PointerEvent): void {
    this.playback.setVolume(this.fracFrom(e));
  }

  // ---- existing seek lifecycle (unchanged) ----
  onSeekStart(): void {
    this._seeking.set(true);
    this._seekAcknowledged = false;
  }

  onSeekEnd(value: number): void {
    this.displayPosition.set(value);
    this.playback.seek(value).subscribe({
      complete: () => {
        this._seekAcknowledged = true;
      },
      error: () => {
        this._seeking.set(false);
      }
    });
  }

  togglePlay(): void {
    if (this.playback.isPlaying()) {
      this.playback.pause();
    } else {
      this.playback.play();
    }
  }

  onTrackSelected(track: TrackDto): void {
    const collection = this.playback.currentCollection();
    if (collection) {
      this.playback.playTrack(collection.id, track.id);
    }
  }

  formatTime(seconds: number): string {
    const m = Math.floor(seconds / 60);
    const s = Math.floor(seconds % 60);
    return `${m}:${s.toString().padStart(2, '0')}`;
  }

  // ---- custom seek bar (replaces mat-slider) ----
  private fracFrom(e: PointerEvent): number {
    const el = e.currentTarget as HTMLElement;
    const r = el.getBoundingClientRect();
    return Math.min(100, Math.max(0, (e.clientX - r.left) / r.width * 100));
  }
}
