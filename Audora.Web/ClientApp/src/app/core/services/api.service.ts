import {inject, Injectable} from '@angular/core';
import {HttpClient} from '@angular/common/http';
import {Observable} from 'rxjs';
import {PlaybackStateDto, RemoteSearchResult, ThemeStateDto, VolumeStateDto} from '../models/models';

@Injectable({providedIn: 'root'})
export class ApiService {
  private http = inject(HttpClient);

  private get baseUrl(): string {
    if (location.hostname === 'localhost' && location.port !== '8989') {
      return 'http://localhost:8989';
    }
    return '';
  }

  getPlaybackState(): Observable<PlaybackStateDto> {
    return this.http.get<PlaybackStateDto>(`${this.baseUrl}/api/playback/state`);
  }


  play(): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/api/playback/play`, null);
  }

  pause(): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/api/playback/pause`, null);
  }

  next(): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/api/playback/next`, null);
  }

  previous(): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/api/playback/previous`, null);
  }

  playCollection(collectionId: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/api/playback/play/collection/${collectionId}`, null);
  }

  playTrack(collectionId: string, trackId: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/api/playback/play/collection/${collectionId}/track/${trackId}`, null);
  }

  search(query: string, types?: string[]): Observable<RemoteSearchResult[]> {
    let url = `${this.baseUrl}/api/search?q=${encodeURIComponent(query)}`;
    if (types && types.length > 0) {
      url += `&types=${types.join(',')}`;
    }
    return this.http.get<RemoteSearchResult[]>(url);
  }

  seek(position: number): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/api/playback/seek`, {position});
  }

  browseCollection(collectionId: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/api/browse/collection/${collectionId}`, null);
  }

  getVolume(): Observable<VolumeStateDto> {
    return this.http.get<VolumeStateDto>(`${this.baseUrl}/api/playback/volume`);
  }

  setVolume(volume: number): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/api/playback/volume`, {volume});
  }

  setMute(muted: boolean): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/api/playback/mute`, {muted});
  }

  getTheme(): Observable<ThemeStateDto> {
    return this.http.get<ThemeStateDto>(`${this.baseUrl}/api/theme`);
  }

  artworkUrl(collectionId: string): string {
    return `${this.baseUrl}/api/artwork/${collectionId}`;
  }
}
