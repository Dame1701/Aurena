import { ChangeDetectionStrategy, Component, computed, effect, inject, signal, untracked } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatSliderModule } from '@angular/material/slider';
import { ConnectionBannerComponent } from '../../shared/connection-banner/connection-banner.component';
import { ApiService } from '../../core/services/api.service';
import { PlaybackService } from '../../core/services/playback.service';
import { TrackListComponent } from './track-list/track-list.component';
import { TrackDto } from '../../core/models/models';

@Component({
  selector: 'app-player',
  standalone: true,
  imports: [
    MatButtonModule,
    MatIconModule,
    MatSliderModule,
    ConnectionBannerComponent,
    TrackListComponent
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-connection-banner />

    <div class="player-container">
      <!-- Now playing row: artwork + info side by side -->
      <div class="now-playing-row">
        @if (artworkUrl() && !artworkError()) {
          <div class="artwork-wrapper">
            <img [src]="artworkUrl()!" [alt]="collectionName()" class="artwork"
                 (error)="artworkError.set(true)" />
          </div>
        }
        <div class="now-playing">
          <div class="collection-name">{{ collectionName() }}</div>
          <div class="artist">{{ artist() }}</div>
          <div class="track-name">{{ trackName() }}</div>
        </div>
      </div>

      <!-- Seek bar -->
      <div class="progress-section">
        <mat-slider min="0" max="100" step="0.5" class="seek-slider">
          <input matSliderThumb [value]="displayPosition()"
            (dragStart)="onSeekStart()"
            (dragEnd)="onSeekEnd($any($event).value)" />
        </mat-slider>
        <div class="time-row">
          <span>{{ formatTime(positionSeconds()) }}</span>
          <span>{{ formatTime(duration()) }}</span>
        </div>
      </div>

      <!-- Transport controls -->
      <div class="transport">
        <button mat-icon-button (click)="playback.previous()" aria-label="Previous track">
          <mat-icon>skip_previous</mat-icon>
        </button>
        <button mat-fab (click)="togglePlay()" [attr.aria-label]="playback.isPlaying() ? 'Pause' : 'Play'" class="play-fab">
          <span class="play-icon-wrap">
            <mat-icon [class.icon-visible]="!playback.isPlaying()">play_arrow</mat-icon>
            <mat-icon [class.icon-visible]="playback.isPlaying()">pause</mat-icon>
          </span>
        </button>
        <button mat-icon-button (click)="playback.next()" aria-label="Next track">
          <mat-icon>skip_next</mat-icon>
        </button>
      </div>

      <!-- Volume control -->
      <div class="volume-row">
        <button mat-icon-button
          (click)="playback.toggleMute()"
          [attr.aria-label]="playback.isMuted() ? 'Unmute' : 'Mute'">
          <mat-icon>{{ playback.isMuted() ? 'volume_off' : 'volume_up' }}</mat-icon>
        </button>
        <mat-slider min="0" max="100" step="1" class="volume-slider"
          [class.muted]="playback.isMuted()">
          <input matSliderThumb
            [value]="playback.volume()"
            (valueChange)="playback.setVolume($event)" />
        </mat-slider>
      </div>

      <!-- Track list -->
      <div class="track-list-section">
        @if (tracks().length > 0) {
          <app-track-list
            [tracks]="tracks()"
            [activeIndex]="playback.activeTrackIndex()"
            (trackSelected)="onTrackSelected($event)" />
        } @else {
          <p class="no-tracks">No tracks loaded</p>
        }
      </div>
    </div>
  `,
  styles: [`
    :host { display: flex; flex-direction: column; height: 100%; overflow: hidden; }

    .player-container {
      flex: 1;
      overflow: hidden;
      display: flex;
      flex-direction: column;
    }

    .now-playing-row {
      display: flex;
      flex-direction: row;
      align-items: flex-start;
      padding: 16px;
      gap: 12px;
    }
    .artwork-wrapper {
      flex-shrink: 0;
      align-self: flex-start;
      width: 91px;
      height: 91px;
      overflow: hidden;
      border-radius: 4px;
    }
    .artwork {
      width: 91px;
      height: 91px;
      object-fit: cover;
    }

    .now-playing {
      flex: 1;
      min-width: 0;
      display: flex;
      flex-direction: column;
      justify-content: center;
    }
    .collection-name { font-size: 23px; font-weight: 600; line-height: 1.3; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .artist { font-size: 19px; opacity: 0.7; margin-top: 2px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .track-name { font-size: 20px; margin-top: 6px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }

    .progress-section {
      padding: 0 8px;
    }
    .seek-slider { width: 100%; }
    .time-row {
      display: flex;
      justify-content: space-between;
      font-size: 12px;
      opacity: 0.6;
      margin-top: -8px;
      padding: 0 8px;
    }

    .transport {
      display: flex;
      align-items: center;
      justify-content: center;
      gap: 16px;
      padding: 16px;
    }
    .transport button[mat-icon-button] { font-size: 32px; width: 48px; height: 48px; }
    .transport mat-icon { font-size: 32px; width: 32px; height: 32px; }
    .play-icon-wrap { position: relative; display: flex; align-items: center; justify-content: center; width: 32px; height: 32px; }
    .play-icon-wrap mat-icon { position: absolute; opacity: 0; transition: opacity 0.2s ease; }
    .play-icon-wrap mat-icon.icon-visible { opacity: 1; }

    .volume-row {
      display: flex;
      align-items: center;
      gap: 4px;
      padding: 0 12px 8px;
    }
    .volume-slider { flex: 1; }
    .volume-slider.muted { opacity: 0.45; }

    .track-list-section { flex: 1; overflow-y: auto; }
    .no-tracks { text-align: center; opacity: 0.5; padding: 24px; }
  `]
})
export class PlayerComponent {
  protected playback = inject(PlaybackService);
  private api = inject(ApiService);

  protected collectionName = computed(() => this.playback.playbackState().collectionName ?? 'Nothing playing');
  protected artist = computed(() => this.playback.playbackState().artist ?? '');
  protected trackName = computed(() => this.playback.playbackState().trackName ?? '');
  protected tracks = computed(() => this.playback.currentCollection()?.tracks ?? []);

  protected artworkUrl = computed(() => {
    const collection = this.playback.currentCollection();
    if (!collection) return null;
    return this.api.artworkUrl(collection.id);
  });
  protected artworkError = signal(false);

  // position() is 0–100 (percentage), duration() is in seconds
  protected position = computed(() => this.playback.position()?.position ?? 0);
  protected duration = computed(() => this.playback.position()?.durationSeconds ?? this.playback.playbackState().durationSeconds ?? 0);
  protected positionSeconds = computed(() => this.position() / 100 * this.duration());

  // displayPosition drives the slider thumb. While seeking we write to it directly;
  // when not seeking it tracks the live position signal.
  protected displayPosition = signal(0);
  private _seeking = signal(false);
  // HTTP acknowledged the seek but we wait for the next position tick before unfreezing,
  // so the slider doesn't snap back to a stale SignalR value.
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

  onSeekStart(): void {
    this._seeking.set(true);
    this._seekAcknowledged = false;
  }

  onSeekEnd(value: number): void {
    this.displayPosition.set(value);
    this.playback.seek(value).subscribe({
      complete: () => { this._seekAcknowledged = true; },
      error: () => { this._seeking.set(false); }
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
}
