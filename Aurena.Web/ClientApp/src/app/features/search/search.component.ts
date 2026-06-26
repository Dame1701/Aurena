import {ChangeDetectionStrategy, Component, computed, inject, signal} from '@angular/core';
import {FormControl, ReactiveFormsModule} from '@angular/forms';
import {Router} from '@angular/router';
import {MatButtonModule} from '@angular/material/button';
import {MatFormFieldModule} from '@angular/material/form-field';
import {MatIconModule} from '@angular/material/icon';
import {MatInputModule} from '@angular/material/input';
import {MatProgressSpinnerModule} from '@angular/material/progress-spinner';
import {MatTooltipModule} from '@angular/material/tooltip';
import {debounceTime, distinctUntilChanged} from 'rxjs';
import {ConnectionBannerComponent} from '../../shared/connection-banner/connection-banner.component';
import {PlaybackService} from '../../core/services/playback.service';
import {SearchService} from '../../core/services/search.service';
import {SearchResultItemComponent} from './search-result-item/search-result-item.component';
import {RemoteSearchResult} from '../../core/models/models';

type FilterType =
  'all' | 'album' | 'track' | 'playlist' | 'retrocollection' | 'retrotrack' | 'podcast';

// Icon-only filter chips. A bare icon is a collection; the same icon paired with a music note (note:
// true) is that collection's track-level variant — album↔track and retro↔retro-track read as
// parent-vs-children. label doubles as tooltip and aria-label.
interface SearchFilter {
  value: FilterType;
  icon: string;
  note?: boolean;
  label: string;
}

@Component({
  selector: 'app-search',
  standalone: true,
  imports: [
    ReactiveFormsModule,
    MatFormFieldModule,
    MatInputModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
    ConnectionBannerComponent,
    SearchResultItemComponent
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './search.component.html',
  styleUrl: './search.component.css'
})
export class SearchComponent {
  readonly filters: SearchFilter[] = [
    {value: 'all', icon: 'apps', label: 'All'},
    {value: 'album', icon: 'album', label: 'Albums'},
    {value: 'track', icon: 'album', note: true, label: 'Album tracks'},
    {value: 'playlist', icon: 'queue_music', label: 'Playlists'},
    {value: 'retrocollection', icon: 'memory', label: 'Retro collections'},
    {value: 'retrotrack', icon: 'memory', note: true, label: 'Retro tracks'},
    {value: 'podcast', icon: 'podcasts', label: 'Podcasts'}
  ];
  protected searchService = inject(SearchService);
  protected queryControl = new FormControl('');
  protected activeFilter = signal<FilterType>('all');
  protected results = computed(() => this.searchService.results());
  private playback = inject(PlaybackService);
  private router = inject(Router);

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
    // Only track-level results (album track, retro track) carry a collectionId; everything else is a
    // collection played by its own id.
    if (result.collectionId) {
      this.playback.playTrack(result.collectionId, result.id);
    } else {
      this.playback.playCollection(result.id);
    }
    this.router.navigate(['/player']);
  }

  onResultBrowsed(result: RemoteSearchResult): void {
    this.playback.browseCollection(result.collectionId ?? result.id);
  }

  private doSearch(query: string): void {
    const filter = this.activeFilter();
    const types = filter === 'all' ? undefined : [filter];
    this.searchService.search(query, types);
  }
}
