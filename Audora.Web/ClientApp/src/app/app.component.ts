import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { MatIconModule } from '@angular/material/icon';
import { MatButtonModule } from '@angular/material/button';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet, RouterLink, RouterLinkActive, MatIconModule, MatButtonModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="app-shell">
      <main class="content">
        <router-outlet />
      </main>
      <nav class="bottom-nav" aria-label="Main navigation">
        <a routerLink="/player" routerLinkActive="active" class="nav-item" aria-label="Player">
          <mat-icon>play_circle</mat-icon>
          <span>Player</span>
        </a>
        <a routerLink="/search" routerLinkActive="active" class="nav-item" aria-label="Search">
          <mat-icon>search</mat-icon>
          <span>Search</span>
        </a>
      </nav>
    </div>
  `,
  styleUrl: './app.component.scss'
})
export class AppComponent {}
