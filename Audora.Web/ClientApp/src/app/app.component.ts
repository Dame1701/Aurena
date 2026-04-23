import {ChangeDetectionStrategy, Component, computed, effect, inject} from '@angular/core';
import {Router, RouterLink, RouterLinkActive, RouterOutlet} from '@angular/router';
import {MatIconModule} from '@angular/material/icon';
import {MatButtonModule} from '@angular/material/button';
import {JukeboxService} from './core/services/jukebox.service';
import {SignalRService} from './core/services/signalr.service';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet, RouterLink, RouterLinkActive, MatIconModule, MatButtonModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './app.component.html',
  styleUrl: './app.component.scss'
})
export class AppComponent {
  protected jukebox = inject(JukeboxService);
  private signalR = inject(SignalRService);
  private router = inject(Router);

  protected showPlayerNav = computed(() => this.signalR.appMode() === 'player');
  protected showJukeboxNav = computed(() => this.signalR.appMode() === 'jukebox' && this.jukebox.available());

  constructor() {
    effect(() => {
      const mode = this.signalR.appMode();
      const url = this.router.url;
      if (mode === 'jukebox' && url !== '/jukebox') {
        this.router.navigate(['/jukebox']);
      } else if (mode === 'player' && url === '/jukebox') {
        this.router.navigate(['/player']);
      }
    });
  }
}
