import {ChangeDetectionStrategy, Component, inject} from '@angular/core';
import {MatButtonModule} from '@angular/material/button';
import {MatIconModule} from '@angular/material/icon';
import {MatProgressSpinnerModule} from '@angular/material/progress-spinner';
import {SseService} from '../../core/services/sse.service';

@Component({
  selector: 'app-connection-banner',
  standalone: true,
  imports: [MatButtonModule, MatIconModule, MatProgressSpinnerModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './connection-banner.component.html',
  styleUrl: './connection-banner.component.css'
})
export class ConnectionBannerComponent {
  protected signalR = inject(SseService);

  retry(): void {
    this.signalR.start();
  }
}
