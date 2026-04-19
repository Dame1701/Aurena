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
    <div class="dim-overlay" [class.visible]="signalR.connectionStatus() !== 'connected'"></div>
    <div class="connection-overlay"
         [class.visible]="signalR.connectionStatus() !== 'connected'"
         [class.disconnected]="signalR.connectionStatus() === 'disconnected'">
      @if (signalR.connectionStatus() === 'connecting') {
        <mat-spinner diameter="16" />
        <span>Reconnecting...</span>
      } @else {
        <mat-icon>wifi_off</mat-icon>
        <span>Disconnected</span>
        <button mat-button (click)="retry()">Retry</button>
      }
    </div>
  `,
  styles: [`
    .dim-overlay {
      position: fixed;
      inset: 0;
      background: rgba(0, 0, 0, 0.5);
      z-index: 999;
      opacity: 0;
      pointer-events: none;
      transition: opacity 0.3s ease;
    }
    .dim-overlay.visible {
      opacity: 1;
      pointer-events: auto;
      transition: opacity 0.3s ease 0.8s;
    }
    .connection-overlay {
      position: fixed;
      top: 0;
      left: 0;
      right: 0;
      display: flex;
      align-items: center;
      justify-content: center;
      gap: 8px;
      height: 40px;
      padding: 0 20px;
      background: rgb(245, 158, 11);
      color: #fff;
      font-size: 14px;
      z-index: 1000;
      opacity: 0;
      pointer-events: none;
      transition: opacity 0.3s ease;
    }
    .connection-overlay.visible {
      opacity: 0.95;
      pointer-events: auto;
      transition: opacity 0.3s ease 0.8s;
    }
    .connection-overlay.disconnected {
      background: rgba(239, 68, 68, 0.88);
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
