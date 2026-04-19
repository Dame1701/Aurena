import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { SignalRService } from '../../core/services/signalr.service';

@Component({
  selector: 'app-connection-banner',
  standalone: true,
  imports: [MatButtonModule, MatIconModule, MatProgressSpinnerModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './connection-banner.component.html',
  styleUrl: './connection-banner.component.css'
})
export class ConnectionBannerComponent {
  protected signalR = inject(SignalRService);

  retry(): void {
    this.signalR.start();
  }
}
