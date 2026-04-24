import {inject} from '@angular/core';
import {CanActivateFn, Router} from '@angular/router';
import {SignalRService} from '../services/signalr.service';

export const modeGuard: CanActivateFn = (route) => {
  const signalr = inject(SignalRService);
  const router = inject(Router);
  const mode = signalr.appMode();
  const path = route.routeConfig?.path;

  if (mode === 'jukebox' && path !== 'jukebox') {
    return router.createUrlTree(['/jukebox']);
  }
  if (mode === 'player' && path === 'jukebox') {
    return router.createUrlTree(['/player']);
  }
  return true;
};
