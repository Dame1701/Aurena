import {inject, Injectable, signal} from '@angular/core';
import {HttpClient} from '@angular/common/http';
import {firstValueFrom} from 'rxjs';
import {JukeboxUser} from '../models/models';

const STORAGE_KEY = 'jukebox_user';
const LAST_USED_KEY = 'jukebox_last_used';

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

  get storedEmail(): string {
    const stored = localStorage.getItem(STORAGE_KEY);
    if (!stored) return '';
    try {
      return (JSON.parse(stored) as { email?: string }).email ?? '';
    } catch {
      return '';
    }
  }

  get lastUsed(): { name: string; email: string } | null {
    const stored = localStorage.getItem(LAST_USED_KEY);
    if (!stored) return null;
    try {
      return JSON.parse(stored);
    } catch {
      return null;
    }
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
    // Store email alongside the user so reAuth() can use it after an app restart.
    localStorage.setItem(STORAGE_KEY, JSON.stringify({...user, email}));
    this.currentUser.set(user);
    return user;
  }

  async reAuth(): Promise<boolean> {
    const user = this.currentUser();
    if (!user) return false;
    const email = this.storedEmail;
    try {
      const refreshed = await firstValueFrom(
        this.http.post<JukeboxUser>(`${this.baseUrl}/api/jukebox/auth`, {name: user.name, email})
      );
      localStorage.setItem(STORAGE_KEY, JSON.stringify({...refreshed, email}));
      this.currentUser.set(refreshed);
      return true;
    } catch {
      return false;
    }
  }

  logout(): void {
    const user = this.currentUser();
    if (user) {
      const email = this.storedEmail;
      localStorage.setItem(LAST_USED_KEY, JSON.stringify({name: user.name, email}));
    }
    localStorage.removeItem(STORAGE_KEY);
    this.currentUser.set(null);
  }

  authHeaders(): Record<string, string> {
    const token = this.token;
    return token ? {'Authorization': `Bearer ${token}`} : {};
  }
}
