import {ChangeDetectionStrategy, Component, input, output, signal} from '@angular/core';
import {MatIconModule} from '@angular/material/icon';
import {JukeboxEntry} from '../../../core/models/models';

@Component({
  selector: 'app-queue-entry',
  standalone: true,
  imports: [MatIconModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './queue-entry.component.html',
  styleUrl: './queue-entry.component.css'
})
export class QueueEntryComponent {
  readonly entry = input.required<JukeboxEntry>();
  readonly position = input.required<number>();
  readonly isOwn = input(false);
  readonly remove = output<string>();

  protected removing = signal(false);

  hue(name: string | null | undefined): number {
    const s = name ?? '';
    let h = 0;
    for (let i = 0; i < s.length; i++) h = (h * 31 + s.charCodeAt(i)) % 360;
    return h;
  }

  initial(name: string | null | undefined): string {
    return (name ?? '?').trim().charAt(0).toUpperCase() || '?';
  }

  formatDuration(seconds: number | null): string {
    if (!seconds) return '';
    const m = Math.floor(seconds / 60);
    const s = Math.floor(seconds % 60);
    return `${m}:${s.toString().padStart(2, '0')}`;
  }

  onRemove(): void {
    // play the exit animation, then tell the parent to drop it
    this.removing.set(true);
    setTimeout(() => this.remove.emit(this.entry().entryId), 320);
  }
}
