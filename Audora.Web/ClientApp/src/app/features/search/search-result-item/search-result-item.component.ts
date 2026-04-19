import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { MatListModule } from '@angular/material/list';
import { RemoteSearchResult } from '../../../core/models/models';

@Component({
  selector: 'app-search-result-item',
  standalone: true,
  imports: [MatListModule, MatIconModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-list-item>
      <mat-icon matListItemIcon>{{ icon() }}</mat-icon>
      <span matListItemTitle>{{ result().title }}</span>
      @if (result().artist || result().subtitle) {
        <span matListItemLine>{{ result().artist }}{{ result().artist && result().subtitle ? ' — ' : '' }}{{ result().subtitle }}</span>
      }
    </mat-list-item>
  `
})
export class SearchResultItemComponent {
  result = input.required<RemoteSearchResult>();

  protected icon = () => {
    switch (this.result().type) {
      case 'album': return 'album';
      case 'playlist': return 'queue_music';
      default: return 'music_note';
    }
  };
}
