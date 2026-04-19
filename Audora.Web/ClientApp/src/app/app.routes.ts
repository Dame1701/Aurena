import { Routes } from '@angular/router';

export const routes: Routes = [
  { path: '', redirectTo: 'player', pathMatch: 'full' },
  {
    path: 'player',
    loadComponent: () => import('./features/player/player.component').then(m => m.PlayerComponent)
  },
  {
    path: 'search',
    loadComponent: () => import('./features/search/search.component').then(m => m.SearchComponent)
  },
  { path: '**', redirectTo: 'player' }
];
