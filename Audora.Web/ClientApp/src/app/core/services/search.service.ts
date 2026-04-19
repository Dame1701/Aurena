import {inject, Injectable, signal} from '@angular/core';
import {RemoteSearchResult} from '../models/models';
import {ApiService} from './api.service';

@Injectable({providedIn: 'root'})
export class SearchService {
  readonly results = signal<RemoteSearchResult[]>([]);
  readonly loading = signal(false);
  private api = inject(ApiService);

  search(query: string, types?: string[]): void {
    if (!query.trim()) {
      this.results.set([]);
      return;
    }
    this.loading.set(true);
    this.api.search(query, types).subscribe({
      next: results => {
        this.results.set(results);
        this.loading.set(false);
      },
      error: () => this.loading.set(false)
    });
  }

  clear(): void {
    this.results.set([]);
  }
}
