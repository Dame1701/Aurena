import {ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal} from '@angular/core';
import {MatIconModule} from '@angular/material/icon';
import {ApiService} from '../../../core/services/api.service';

// Artwork thumbnail for a queued or now-playing jukebox track. Album tracks resolve to cover art;
// sources without artwork (e.g. retro tracks) 404 and fall back to the chip icon rather than the
// browser's broken-image glyph. Fills its container, which owns the size/rounding.
@Component({
  selector: 'app-track-art',
  standalone: true,
  imports: [MatIconModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (url() && !error()) {
      <img (error)="error.set(true)" [src]="url()!" alt=""/>
    } @else {
      <mat-icon class="chip">memory</mat-icon>
    }
  `,
  styles: `
    :host {
      display: flex;
      align-items: center;
      justify-content: center;
      width: 100%;
      height: 100%;
      font-size: 30px;
    }

    img {
      width: 100%;
      height: 100%;
      object-fit: cover;
      display: block;
    }

    .chip {
      width: 1em;
      height: 1em;
      font-size: 1em;
      line-height: 1;
      color: var(--text-low);
    }
  `
})
export class TrackArtComponent {
  readonly collectionId = input<string | null>(null);
  // Reset on track change so a new album track re-attempts its image after a retro track failed.
  protected error = linkedSignal(() => {
    this.collectionId();
    return false;
  });
  private api = inject(ApiService);
  protected url = computed(() => {
    const id = this.collectionId();
    return id ? this.api.artworkUrl(id) : null;
  });
}
