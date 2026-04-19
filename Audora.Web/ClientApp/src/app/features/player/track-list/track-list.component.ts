import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { MatListModule } from '@angular/material/list';
import { TrackDto } from '../../../core/models/models';

@Component({
  selector: 'app-track-list',
  standalone: true,
  imports: [MatListModule, MatIconModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <mat-nav-list class="track-list">
      @for (track of tracks(); track track.id; let i = $index) {
        <mat-list-item
          (click)="trackSelected.emit(track)"
          [class.active]="i === activeIndex()"
          [class.even]="i % 2 === 0">
          <mat-icon matListItemIcon>
            {{ i === activeIndex() ? 'play_arrow' : 'music_note' }}
          </mat-icon>
          <span matListItemTitle>{{ track.name }}</span>
          <span matListItemMeta>{{ formatDuration(track.durationSeconds) }}</span>
        </mat-list-item>
      }
    </mat-nav-list>
  `,
  styles: [`
    .track-list { padding: 0; }
    mat-list-item { border-radius: 0 !important; }
    mat-list-item.even { background: rgba(255, 255, 255, 0.06); }
    mat-list-item.active {
      background: rgba(103, 58, 183, 0.15);
    }
    mat-list-item.active mat-icon { color: #7c4dff; }
  `]
})
export class TrackListComponent {
  tracks = input<TrackDto[]>([]);
  activeIndex = input<number>(0);
  trackSelected = output<TrackDto>();

  formatDuration(seconds: number): string {
    const m = Math.floor(seconds / 60);
    const s = Math.floor(seconds % 60);
    return `${m}:${s.toString().padStart(2, '0')}`;
  }
}
