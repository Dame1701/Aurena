import {Injectable, OnDestroy, signal} from '@angular/core';
import {
  ConnectionStatus,
  JukeboxState,
  PositionChangedDto,
  ThemeStateDto,
  TrackChangedDto,
  TrackCollectionDto,
  VolumeStateDto
} from '../models/models';
import {SseEvents} from './sse-events';

@Injectable({providedIn: 'root'})
export class SseService implements OnDestroy {
  readonly connectionStatus = signal<ConnectionStatus>('disconnected');
  readonly appMode = signal<'player' | 'jukebox'>('player');
  readonly playbackStateChanged = signal<{ state: string } | null>(null);
  readonly trackChanged = signal<TrackChangedDto | null>(null);
  readonly positionChanged = signal<PositionChangedDto | null>(null);
  readonly volumeChanged = signal<VolumeStateDto | null>(null);
  readonly collectionBrowsed = signal<TrackCollectionDto | null>(null);
  readonly jukeboxQueueChanged = signal<JukeboxState | null>(null);
  readonly themeChanged = signal<ThemeStateDto | null>(null);

  private source: EventSource | null = null;
  private destroyed = false;

  constructor() {
    document.addEventListener('visibilitychange', () => {
      if (document.visibilityState === 'visible') {
        this.start();
      }
    });

    this.start();
  }

  // EventSource reconnects natively, but its internal retry timer is slow. start()
  // forces an immediate reconnect whenever we're not already open — so the retry
  // button and tab-focus give an instant reconnect instead of waiting on the timer.
  start(): void {
    if (this.destroyed) return;
    if (this.source?.readyState === EventSource.OPEN) return;

    // Drop any stalled/half-open socket so the new connection starts right away.
    this.source?.close();

    this.connectionStatus.set('connecting');
    this.source = new EventSource(this.resolveUrl());

    this.source.onopen = () => this.connectionStatus.set('connected');
    this.source.onerror = () => {
      // EventSource auto-reconnects while readyState is CONNECTING; only report
      // a hard close as disconnected.
      this.connectionStatus.set(
        this.source?.readyState === EventSource.CLOSED ? 'disconnected' : 'connecting'
      );
    };

    this.listen(SseEvents.PlaybackStateChanged, (d: { state: string }) => this.playbackStateChanged.set(d));
    this.listen(SseEvents.TrackChanged, (d: TrackChangedDto) => this.trackChanged.set(d));
    this.listen(SseEvents.PositionChanged, (d: PositionChangedDto) => this.positionChanged.set(d));
    this.listen(SseEvents.VolumeChanged, (d: VolumeStateDto) => this.volumeChanged.set(d));
    this.listen(SseEvents.CollectionBrowsed, (d: TrackCollectionDto) => this.collectionBrowsed.set(d));
    this.listen(SseEvents.JukeboxQueueChanged, (d: JukeboxState) => this.jukeboxQueueChanged.set(d));
    this.listen(SseEvents.AppModeChanged, (d: { mode: string }) => this.appMode.set(d.mode as 'player' | 'jukebox'));
    this.listen(SseEvents.ThemeChanged, (d: ThemeStateDto) => this.themeChanged.set(d));
  }

  ngOnDestroy(): void {
    this.destroyed = true;
    this.source?.close();
    this.source = null;
  }

  private listen<T>(eventName: string, handler: (data: T) => void): void {
    this.source?.addEventListener(eventName, (e: MessageEvent) => handler(JSON.parse(e.data) as T));
  }

  private resolveUrl(): string {
    // In production the app is served from the same origin as the API.
    // During ng serve (dev), point to the Aurena API port.
    if (location.hostname === 'localhost' && location.port !== '8989') {
      return 'http://localhost:8989/api/events';
    }
    return '/api/events';
  }
}
