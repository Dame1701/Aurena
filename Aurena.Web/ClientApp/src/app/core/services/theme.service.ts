import {effect, inject, Injectable} from '@angular/core';
import {ApiService} from './api.service';
import {SseService} from './sse.service';

/**
 * Mirrors the accent colour configured in the Aurena desktop app onto the web UI's
 * CSS custom properties. The colour arrives two ways: a one-shot REST fetch on boot
 * (so first paint is correct, no purple flash) and live SSE `theme-changed` events
 * when the desktop accent changes.
 */
@Injectable({providedIn: 'root'})
export class ThemeService {
  private api = inject(ApiService);
  private sse = inject(SseService);

  constructor() {
    this.api.getTheme().subscribe({
      next: t => this.applyAccent(t.accent),
      error: () => { /* leave the stylesheet default in place */
      }
    });

    effect(() => {
      const theme = this.sse.themeChanged();
      if (theme) {
        this.applyAccent(theme.accent);
      }
    });
  }

  private applyAccent(hex: string): void {
    const rgb = this.parseHex(hex);
    if (!rgb) return;

    const {r, g, b} = rgb;
    const root = document.documentElement.style;
    root.setProperty('--accent', hex);
    root.setProperty('--accent-soft', `rgba(${r}, ${g}, ${b}, 0.16)`);
    root.setProperty('--accent-line', `rgba(${r}, ${g}, ${b}, 0.34)`);
    root.setProperty('--accent-ink', this.isLight(r, g, b) ? '#0d0c15' : '#fcfbff');
  }

  private parseHex(hex: string): { r: number; g: number; b: number } | null {
    const m = /^#?([0-9a-f]{2})([0-9a-f]{2})([0-9a-f]{2})$/i.exec(hex.trim());
    if (!m) return null;
    return {r: parseInt(m[1], 16), g: parseInt(m[2], 16), b: parseInt(m[3], 16)};
  }

  // Relative luminance — picks dark ink text on a light accent and vice versa.
  private isLight(r: number, g: number, b: number): boolean {
    return (0.2126 * r + 0.7152 * g + 0.0722 * b) / 255 > 0.6;
  }
}
