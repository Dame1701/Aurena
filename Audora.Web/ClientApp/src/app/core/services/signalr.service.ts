import {Injectable, OnDestroy, signal} from '@angular/core';
import * as signalR from '@microsoft/signalr';
import {
  ConnectionStatus,
  JukeboxState,
  PositionChangedDto,
  TrackChangedDto,
  TrackCollectionDto,
  VolumeStateDto
} from '../models/models';
import {HubEvents} from './hub-events';

@Injectable({providedIn: 'root'})
export class SignalRService implements OnDestroy {
  readonly connectionStatus = signal<ConnectionStatus>('disconnected');
  readonly appMode = signal<'player' | 'jukebox'>('player');
  readonly playbackStateChanged = signal<{ state: string } | null>(null);
  readonly trackChanged = signal<TrackChangedDto | null>(null);
  readonly positionChanged = signal<PositionChangedDto | null>(null);
  readonly volumeChanged = signal<VolumeStateDto | null>(null);
  readonly collectionBrowsed = signal<TrackCollectionDto | null>(null);
  readonly jukeboxQueueChanged = signal<JukeboxState | null>(null);

  private connection: signalR.HubConnection;
  private destroyed = false;

  constructor() {
    const hubUrl = this.resolveHubUrl();
    this.connection = new signalR.HubConnectionBuilder()
      .withUrl(hubUrl)
      .withAutomaticReconnect({nextRetryDelayInMilliseconds: () => 2000})
      .build();

    this.connection.on(HubEvents.PlaybackStateChanged, (data: { state: string }) => {
      this.playbackStateChanged.set(data);
    });

    this.connection.on(HubEvents.TrackChanged, (data: TrackChangedDto) => {
      this.trackChanged.set(data);
    });

    this.connection.on(HubEvents.PositionChanged, (data: PositionChangedDto) => {
      this.positionChanged.set(data);
    });

    this.connection.on(HubEvents.VolumeChanged, (data: VolumeStateDto) => {
      this.volumeChanged.set(data);
    });

    this.connection.on(HubEvents.CollectionBrowsed, (data: TrackCollectionDto) => {
      this.collectionBrowsed.set(data);
    });

    this.connection.on(HubEvents.JukeboxQueueChanged, (data: JukeboxState) => {
      this.jukeboxQueueChanged.set(data);
    });

    this.connection.on(HubEvents.AppModeChanged, (data: { mode: string }) => {
      this.appMode.set(data.mode as 'player' | 'jukebox');
    });

    this.connection.onreconnecting(() => this.connectionStatus.set('connecting'));
    this.connection.onreconnected(() => this.connectionStatus.set('connected'));
    this.connection.onclose(() => {
      this.connectionStatus.set('disconnected');
      // withAutomaticReconnect only retries after a successful connection.
      // If start() itself fails, schedule a manual retry.
      if (!this.destroyed) {
        setTimeout(() => this.start(), 2000);
      }
    });

    document.addEventListener('visibilitychange', () => {
      if (document.visibilityState === 'visible') {
        this.start();
      }
    });

    this.start();
  }

  async start(): Promise<void> {
    if (this.destroyed) return;
    if (this.connection.state !== signalR.HubConnectionState.Disconnected) return;

    this.connectionStatus.set('connecting');
    try {
      await this.connection.start();
      this.connectionStatus.set('connected');
    } catch {
      this.connectionStatus.set('disconnected');
      // Retry the initial connection after a delay
      if (!this.destroyed) {
        setTimeout(() => this.start(), 2000);
      }
    }
  }

  async ngOnDestroy(): Promise<void> {
    this.destroyed = true;
    await this.connection.stop();
  }

  private resolveHubUrl(): string {
    // In production the app is served from the same origin as the API.
    // During ng serve (dev), point to the Audora API port.
    if (location.hostname === 'localhost' && location.port !== '8989') {
      return 'http://localhost:8989/hubs/audio';
    }
    return '/hubs/audio';
  }
}
