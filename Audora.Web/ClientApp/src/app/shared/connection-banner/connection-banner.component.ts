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
  template: `
    @if (signalR.connectionStatus() !== 'connected') {
      <div class="connection-banner" [class.disconnected]="signalR.connectionStatus() === 'disconnected'">
        @if (signalR.connectionStatus() === 'connecting') {
          <mat-spinner diameter="16" />
          <span>Reconnecting...</span>
        } @else {
          <mat-icon>wifi_off</mat-icon>
          <span>Disconnected</span>
          <button mat-button (click)="retry()">Retry</button>
        }
      </div>
    }
  `,
  styles: [`
    .connection-banner {
      display: flex;
      align-items: center;
      gap: 8px;
      padding: 8px 16px;
      background: #f59e0b;
      color: #000;
      font-size: 14px;
      justify-content: center;
    }
    .connection-banner.disconnected {
      background: #ef4444;
      color: #fff;
    }
    mat-spinner { opacity: 0.8; }
  `]
})
export class ConnectionBannerComponent {
  protected signalR = inject(SignalRService);

  retry(): void {
    this.signalR.start();
  }
}
