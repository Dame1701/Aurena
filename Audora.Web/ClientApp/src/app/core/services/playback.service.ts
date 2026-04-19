import { Injectable, computed, effect, inject, signal } from '@angular/core';
import { PlaybackStateDto, PositionChangedDto, TrackCollectionDto } from '../models/models';
import { ApiService } from './api.service';
import { SignalRService } from './signalr.service';

const DEFAULT_STATE: PlaybackStateDto = {
  state: 'NoMedia',
  trackIndex: 0,
  trackName: null,
  collectionName: null,
  artist: null,
  position: 0,
  durationSeconds: null
};

@Injectable({ providedIn: 'root' })
export class PlaybackService {
  private api = inject(ApiService);
  private signalR = inject(SignalRService);

  // Non-null default prevents effects from silently dropping updates when
  // the initial REST response hasn't arrived yet.
  readonly playbackState = signal<PlaybackStateDto>(DEFAULT_STATE);
  readonly currentCollection = signal<TrackCollectionDto | null>(null);
  readonly position = signal<PositionChangedDto | null>(null);

  readonly isPlaying = computed(() => this.playbackState().state === 'Playing');
  readonly currentTrackIndex = computed(
    () => this.signalR.trackChanged()?.trackIndex ?? this.playbackState().trackIndex ?? 0
  );

  constructor() {
    this.api.getPlaybackState().subscribe(state => this.playbackState.set(state));

    effect(() => {
      const stateChange = this.signalR.playbackStateChanged();
      if (stateChange) {
        this.playbackState.update(prev => ({ ...prev, state: stateChange.state }));
      }
    });

    effect(() => {
      const trackChange = this.signalR.trackChanged();
      if (trackChange) {
        this.currentCollection.set(trackChange.collection);
        this.playbackState.update(prev => ({
          ...prev,
          trackIndex: trackChange.trackIndex,
          trackName: trackChange.collection.tracks[trackChange.trackIndex]?.name ?? null,
          collectionName: trackChange.collection.name,
          artist: trackChange.collection.artist
        }));
      }
    });

    effect(() => {
      const pos = this.signalR.positionChanged();
      if (pos) {
        this.position.set(pos);
      }
    });
  }

  play(): void {
    // Optimistic update — icon responds immediately without waiting for SignalR round-trip.
    this.playbackState.update(prev => ({ ...prev, state: 'Playing' }));
    this.api.play().subscribe();
  }

  pause(): void {
    this.playbackState.update(prev => ({ ...prev, state: 'Paused' }));
    this.api.pause().subscribe();
  }

  next(): void { this.api.next().subscribe(); }
  previous(): void { this.api.previous().subscribe(); }

  playCollection(collectionId: string): void {
    this.api.playCollection(collectionId).subscribe();
  }

  playTrack(collectionId: string, trackId: string): void {
    this.api.playTrack(collectionId, trackId).subscribe();
  }
}
