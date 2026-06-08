import {ChangeDetectionStrategy, Component, input, output} from '@angular/core';
import {TrackDto} from '../../../core/models/models';

@Component({
  selector: 'app-track-list',
  standalone: true,
  imports: [],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './track-list.component.html',
  styleUrl: './track-list.component.css'
})
export class TrackListComponent {
  tracks = input<TrackDto[]>([]);
  activeIndex = input<number>(0);
  isPlaying = input<boolean>(false);
  trackSelected = output<TrackDto>();

  formatDuration(seconds: number): string {
    const m = Math.floor(seconds / 60);
    const s = Math.floor(seconds % 60);
    return `${m}:${s.toString().padStart(2, '0')}`;
  }
}
