export interface ThemeStateDto {
  accent: string;
}

export interface TrackDto {
  id: string;
  name: string;
  index: number;
  discNumber: number;
  durationSeconds: number;
}

export interface TrackCollectionDto {
  id: string;
  name: string;
  artist: string;
  year: number;
  artworkUrl: string | null;
  tracks: TrackDto[];
}

export interface TrackChangedDto {
  collection: TrackCollectionDto;
  trackIndex: number;
}

export interface PlaybackStateDto {
  state: string;
  trackIndex: number;
  trackName: string | null;
  collectionName: string | null;
  artist: string | null;
  position: number;
  durationSeconds: number | null;
}

export interface PositionChangedDto {
  position: number;
  durationSeconds: number;
}

export interface RemoteSearchResult {
  id: string;
  type: string;
  title: string;
  artist: string | null;
  subtitle: string | null;
  collectionId: string | null;
}

export interface VolumeStateDto {
  volume: number;   // 0–100
  isMuted: boolean;
}

export type ConnectionStatus = 'connected' | 'connecting' | 'disconnected';
export type PlayerState = 'Playing' | 'Paused' | 'Stopped';

// Jukebox
export interface JukeboxEntry {
  entryId: string;
  userId: string;
  username: string;
  collectionId: string;
  trackIndex: number;
  trackTitle: string;
  artist: string | null;
  collectionName: string | null;
  durationSeconds: number | null;
  addedAt: string;
}

export interface JukeboxState {
  isActive: boolean;
  nowPlaying: JukeboxEntry | null;
  queue: JukeboxEntry[];
}

export interface JukeboxUserStatus {
  queuedCount: number;
  inCooldown: boolean;
  cooldownRemainingSeconds: number | null;
  nextPosition: number | null;
}

export interface JukeboxUser {
  userId: string;
  token: string;
  name: string;
}
