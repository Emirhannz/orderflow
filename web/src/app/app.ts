import { Component, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { Session } from './core/session';

@Component({
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  selector: 'app-root',
  templateUrl: './app.html',
})
export class App {
  protected readonly session = inject(Session);
  private readonly router = inject(Router);
  protected readonly error = signal('');

  protected async logout(): Promise<void> {
    try {
      await this.session.logout();
      this.error.set('');
      await this.router.navigateByUrl('/login');
    } catch {
      this.error.set('Oturum kapatılamadı.');
    }
  }
}
