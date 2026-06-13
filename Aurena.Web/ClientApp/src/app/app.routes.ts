import {Routes} from '@angular/router';
import {modeGuard} from './core/guards/mode.guard';

export const routes: Routes = [
  {path: '', redirectTo: 'player', pathMatch: 'full'},
  {
    path: 'player',
    canActivate: [modeGuard],
    loadComponent: () => import('./features/player/player.component').then(m => m.PlayerComponent)
  },
  {
    path: 'search',
    canActivate: [modeGuard],
    loadComponent: () => import('./features/search/search.component').then(m => m.SearchComponent)
  },
  {
    path: 'jukebox',
    canActivate: [modeGuard],
    loadComponent: () => import('./features/jukebox/jukebox.component').then(m => m.JukeboxComponent)
  },
  {path: '**', redirectTo: 'player'}
];
