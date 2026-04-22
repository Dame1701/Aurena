import {ChangeDetectionStrategy, Component, input, output} from '@angular/core';
import {MatIconModule} from '@angular/material/icon';
import {MatButtonModule} from '@angular/material/button';
import {JukeboxEntry} from '../../../core/models/models';

@Component({
  selector: 'app-queue-entry',
  standalone: true,
  imports: [MatIconModule, MatButtonModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './queue-entry.component.html'
})
export class QueueEntryComponent {
  readonly entry = input.required<JukeboxEntry>();
  readonly position = input.required<number>();
  readonly isOwn = input(false);
  readonly remove = output<string>();

  formatDuration(seconds: number | null): string {
    if (!seconds) return '';
    const m = Math.floor(seconds / 60);
    const s = Math.floor(seconds % 60);
    return `${m}:${s.toString().padStart(2, '0')}`;
  }

  onRemove(): void {
    this.remove.emit(this.entry().entryId);
  }
}
