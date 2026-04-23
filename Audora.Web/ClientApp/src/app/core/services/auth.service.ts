import {inject, Injectable, signal} from '@angular/core';
import {HttpClient} from '@angular/common/http';
import {firstValueFrom} from 'rxjs';
import {JukeboxUser} from '../models/models';

const STORAGE_KEY = 'jukebox_user';

@Injectable({providedIn: 'root'})
export class AuthService {
  readonly currentUser = signal<JukeboxUser | null>(null);

  private http = inject(HttpClient);

  constructor() {
    const stored = localStorage.getItem(STORAGE_KEY);
    if (stored) {
      try {
        this.currentUser.set(JSON.parse(stored));
      } catch {
        localStorage.removeItem(STORAGE_KEY);
      }
    }
  }

  get token(): string | null {
    return this.currentUser()?.token ?? null;
  }

  private get baseUrl(): string {
    if (location.hostname === 'localhost' && location.port !== '8989') {
      return 'http://localhost:8989';
    }
    return '';
  }

  async login(name: string, email: string): Promise<JukeboxUser> {
    const user = await firstValueFrom(
      this.http.post<JukeboxUser>(`${this.baseUrl}/api/jukebox/auth`, {name, email})
    );
    localStorage.setItem(STORAGE_KEY, JSON.stringify(user));
    this.currentUser.set(user);
    return user;
  }

  logout(): void {
    localStorage.removeItem(STORAGE_KEY);
    this.currentUser.set(null);
  }

  authHeaders(): Record<string, string> {
    const token = this.token;
    return token ? {'Authorization': `Bearer ${token}`} : {};
  }
}
