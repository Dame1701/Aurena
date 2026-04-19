import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatChipsModule } from '@angular/material/chips';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatListModule } from '@angular/material/list';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { debounceTime, distinctUntilChanged } from 'rxjs';
import { ConnectionBannerComponent } from '../../shared/connection-banner/connection-banner.component';
import { PlaybackService } from '../../core/services/playback.service';
import { SearchService } from '../../core/services/search.service';
import { SearchResultItemComponent } from './search-result-item/search-result-item.component';
import { RemoteSearchResult } from '../../core/models/models';

type FilterType = 'all' | 'album' | 'track' | 'playlist';

@Component({
  selector: 'app-search',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    MatFormFieldModule,
    MatInputModule,
    MatButtonModule,
    MatIconModule,
    MatChipsModule,
    MatListModule,
    MatProgressSpinnerModule,
    ConnectionBannerComponent,
    SearchResultItemComponent
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <app-connection-banner />

    <div class="search-container">
      <mat-form-field appearance="outline" class="search-field">
        <mat-label>Search music</mat-label>
        <input matInput [formControl]="queryControl" placeholder="Albums, tracks, playlists..." />
        <mat-icon matPrefix>search</mat-icon>
        @if (queryControl.value) {
          <button matSuffix mat-icon-button (click)="clearSearch()" aria-label="Clear">
            <mat-icon>close</mat-icon>
          </button>
        }
      </mat-form-field>

      <div class="filter-chips">
        @for (filter of filters; track filter.value) {
          <button
            mat-stroked-button
            [class.active]="activeFilter() === filter.value"
            (click)="setFilter(filter.value)">
            {{ filter.label }}
          </button>
        }
      </div>

      @if (searchService.loading()) {
        <div class="loading">
          <mat-spinner diameter="32" />
        </div>
      } @else if (results().length > 0) {
        <mat-nav-list>
          @for (result of results(); track result.id) {
            <app-search-result-item
              [result]="result"
              (click)="onResultSelected(result)" />
          }
        </mat-nav-list>
      } @else if (queryControl.value && !searchService.loading()) {
        <p class="no-results">No results found</p>
      }
    </div>
  `,
  styles: [`
    :host { display: flex; flex-direction: column; height: 100%; overflow: hidden; }

    .search-container {
      flex: 1;
      overflow-y: auto;
      padding: 16px;
      display: flex;
      flex-direction: column;
      gap: 8px;
    }

    .search-field { width: 100%; }

    .filter-chips {
      display: flex;
      gap: 8px;
      flex-wrap: wrap;
    }
    .filter-chips button.active {
      background: rgba(103, 58, 183, 0.2);
      border-color: #7c4dff;
      color: #7c4dff;
    }

    .loading { display: flex; justify-content: center; padding: 32px; }
    .no-results { text-align: center; opacity: 0.5; padding: 24px; }

    mat-nav-list { padding: 0; }
  `]
})
export class SearchComponent {
  private playback = inject(PlaybackService);
  private router = inject(Router);
  protected searchService = inject(SearchService);

  protected queryControl = new FormControl('');
  protected activeFilter = signal<FilterType>('all');

  readonly filters: { label: string; value: FilterType }[] = [
    { label: 'All', value: 'all' },
    { label: 'Albums', value: 'album' },
    { label: 'Tracks', value: 'track' },
    { label: 'Playlists', value: 'playlist' }
  ];

  protected results = computed(() => this.searchService.results());

  constructor() {
    this.queryControl.valueChanges.pipe(
      debounceTime(400),
      distinctUntilChanged()
    ).subscribe(query => this.doSearch(query ?? ''));
  }

  setFilter(filter: FilterType): void {
    this.activeFilter.set(filter);
    this.doSearch(this.queryControl.value ?? '');
  }

  clearSearch(): void {
    this.queryControl.setValue('');
    this.searchService.clear();
  }

  onResultSelected(result: RemoteSearchResult): void {
    if (result.type === 'track' && result.collectionId) {
      this.playback.playTrack(result.collectionId, result.id);
    } else {
      this.playback.playCollection(result.id);
    }
    this.router.navigate(['/player']);
  }

  onResultBrowsed(result: RemoteSearchResult): void {
    const id = result.type === 'track' ? result.collectionId : result.id;
    if (id) this.playback.browseCollection(id);
  }

  private doSearch(query: string): void {
    const filter = this.activeFilter();
    const types = filter === 'all' ? undefined : [filter];
    this.searchService.search(query, types);
  }
}
