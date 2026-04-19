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
  templateUrl: './search.component.html',
  styleUrl: './search.component.css'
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
