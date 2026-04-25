import {computed, effect, inject, Injectable, signal} from '@angular/core';
import {Observable} from 'rxjs';
import {PlaybackStateDto, PositionChangedDto, TrackCollectionDto} from '../models/models';
import {ApiService} from './api.service';
import {SignalRService} from './signalr.service';

const DEFAULT_STATE: PlaybackStateDto = {
  state: 'NoMedia',
  trackIndex: 0,
  trackName: null,
  collectionName: null,
  artist: null,
  position: 0,
  durationSeconds: null
};

@Injectable({providedIn: 'root'})
export class PlaybackService {
  // the initial REST response hasn't arrived yet.
  readonly playbackState = signal<PlaybackStateDto>(DEFAULT_STATE);
  // browsedCollection — what the track list shows (updated on browse AND on play)
  readonly currentCollection = signal<TrackCollectionDto | null>(null);

  // Non-null default prevents effects from silently dropping updates when
  // playingCollection — only updated when a track actually starts playing
  readonly playingCollection = signal<TrackCollectionDto | null>(null);
  readonly position = signal<PositionChangedDto | null>(null);
  readonly volume = signal<number>(100);
  readonly isMuted = signal<boolean>(false);
  readonly isPlaying = computed(() => this.playbackState().state === 'Playing');
  private api = inject(ApiService);
  private signalR = inject(SignalRService);
  readonly currentTrackIndex = computed(
    () => this.signalR.trackChanged()?.trackIndex ?? this.playbackState().trackIndex ?? 0
  );
  // Active index is only meaningful when the browsed collection is the one actually playing.
  readonly activeTrackIndex = computed(() => {
    const browsed = this.currentCollection();
    const playing = this.playingCollection();
    if (!browsed || !playing || browsed.id !== playing.id) return -1;
    return this.currentTrackIndex();
  });

  constructor() {
    this.api.getPlaybackState().subscribe(state => this.playbackState.set(state));
    this.api.getVolume().subscribe(v => {
      this.volume.set(v.volume);
      this.isMuted.set(v.isMuted);
    });

    effect(() => {
      const stateChange = this.signalR.playbackStateChanged();
      if (stateChange) {
        this.playbackState.update(prev => ({...prev, state: stateChange.state}));
        if (stateChange.state === 'NoMedia') {
          this.currentCollection.set(null);
          this.playingCollection.set(null);
          this.position.set(null);
        }
      }
    });

    effect(() => {
      const trackChange = this.signalR.trackChanged();
      if (trackChange) {
        this.currentCollection.set(trackChange.collection);
        this.playingCollection.set(trackChange.collection);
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

    effect(() => {
      const vol = this.signalR.volumeChanged();
      if (vol) {
        this.volume.set(vol.volume);
        this.isMuted.set(vol.isMuted);
      }
    });
  }

  play(): void {
    // Optimistic update — icon responds immediately without waiting for SignalR round-trip.
    this.playbackState.update(prev => ({...prev, state: 'Playing'}));
    this.api.play().subscribe();
  }

  pause(): void {
    this.playbackState.update(prev => ({...prev, state: 'Paused'}));
    this.api.pause().subscribe();
  }

  next(): void {
    this.api.next().subscribe();
  }

  previous(): void {
    this.api.previous().subscribe();
  }

  seek(position: number): Observable<void> {
    return this.api.seek(position);
  }

  setVolume(volume: number): void {
    this.volume.set(volume);
    this.api.setVolume(volume).subscribe();
  }

  toggleMute(): void {
    const muted = !this.isMuted();
    this.isMuted.set(muted);
    this.api.setMute(muted).subscribe();
  }

  browseCollection(collectionId: string): void {
    this.api.browseCollection(collectionId).subscribe();
  }

  playCollection(collectionId: string): void {
    this.api.playCollection(collectionId).subscribe();
  }

  playTrack(collectionId: string, trackId: string): void {
    this.api.playTrack(collectionId, trackId).subscribe();
  }
}
