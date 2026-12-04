import { HttpClient } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { RouterOutlet } from '@angular/router';

@Component({
  imports: [RouterOutlet],
  selector: 'app-root',
  styleUrl: './app.scss',
  templateUrl: './app.html',
})
export class App {
  protected readonly apiStatus = signal('Kontrol ediliyor');

  constructor() {
    inject(HttpClient)
      .get('/api/health', { responseType: 'text', timeout: 5000 })
      .subscribe({
        next: (response) => this.apiStatus.set(response === 'Healthy' ? 'Bağlı' : 'Yanıt doğrulanamadı'),
        error: () => this.apiStatus.set('Bağlantı kurulamadı'),
      });
  }
}
