import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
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
    MatProgressBarModule,
    MatSliderModule,
    ConnectionBannerComponent,
    TrackListComponent
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-connection-banner />

    <div class="player-container">
      <!-- Artwork -->
      @if (artworkUrl()) {
        <div class="artwork-wrapper">
          <img [src]="artworkUrl()!" [alt]="collectionName()" class="artwork" />
        </div>
      }

      <!-- Now playing info -->
      <div class="now-playing">
        <div class="collection-name">{{ collectionName() }}</div>
        <div class="artist">{{ artist() }}</div>
        <div class="track-name">{{ trackName() }}</div>
      </div>

      <!-- Progress bar -->
      <div class="progress-section">
        <mat-progress-bar mode="determinate" [value]="progressPercent()" />
        <div class="time-row">
          <span>{{ formatTime(position()) }}</span>
          <span>{{ formatTime(duration()) }}</span>
        </div>
      </div>

      <!-- Transport controls -->
      <div class="transport">
        <button mat-icon-button (click)="playback.previous()" aria-label="Previous track">
          <mat-icon>skip_previous</mat-icon>
        </button>
        <button mat-fab (click)="togglePlay()" [attr.aria-label]="playback.isPlaying() ? 'Pause' : 'Play'">
          <mat-icon>{{ playback.isPlaying() ? 'pause' : 'play_arrow' }}</mat-icon>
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
            [activeIndex]="playback.currentTrackIndex()"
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
      overflow-y: auto;
      display: flex;
      flex-direction: column;
      padding-bottom: 16px;
    }

    .artwork-wrapper {
      width: 100%;
      max-height: 280px;
      overflow: hidden;
      background: #1a1a2e;
    }
    .artwork {
      width: 100%;
      height: 280px;
      object-fit: cover;
    }

    .now-playing {
      padding: 16px 16px 8px;
      text-align: center;
    }
    .collection-name { font-size: 18px; font-weight: 600; line-height: 1.3; }
    .artist { font-size: 14px; opacity: 0.7; margin-top: 2px; }
    .track-name { font-size: 16px; margin-top: 6px; }

    .progress-section {
      padding: 8px 16px 0;
    }
    .time-row {
      display: flex;
      justify-content: space-between;
      font-size: 12px;
      opacity: 0.6;
      margin-top: 4px;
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

    .volume-row {
      display: flex;
      align-items: center;
      gap: 4px;
      padding: 0 12px 8px;
    }
    .volume-slider { flex: 1; }
    .volume-slider.muted { opacity: 0.45; }

    .track-list-section { flex: 1; }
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
    if (!collection?.artworkUrl) return null;
    return this.api.artworkUrl(collection.id);
  });

  protected position = computed(() => this.playback.position()?.position ?? 0);
  protected duration = computed(() => this.playback.position()?.durationSeconds ?? this.playback.playbackState().durationSeconds ?? 0);

  protected progressPercent = computed(() => {
    const dur = this.duration();
    return dur > 0 ? (this.position() / dur) * 100 : 0;
  });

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
