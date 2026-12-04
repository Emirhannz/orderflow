import { HttpErrorResponse } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { form, FormField, required, submit } from '@angular/forms/signals';
import { Router } from '@angular/router';
import { Session } from './session';

@Component({
  imports: [FormField],
  template: `
    <section class="login panel">
      <h1>Orderflow’a giriş</h1>
      <form novalidate (submit)="signIn($event)">
        <label for="username">Kullanıcı adı</label>
        <input id="username" autocomplete="username" [formField]="loginForm.username">
        <label for="password">Parola</label>
        <input id="password" type="password" autocomplete="current-password" [formField]="loginForm.password">
        @if (message()) { <p class="error" role="alert">{{ message() }}</p> }
        <button class="primary" [disabled]="loginForm().submitting()">Giriş yap</button>
      </form>
    </section>
  `,
})
export class Login {
  private readonly session = inject(Session);
  private readonly router = inject(Router);
  private readonly credentials = signal({ username: '', password: '' });
  protected readonly message = signal('');
  protected readonly loginForm = form(this.credentials, (path) => {
    required(path.username);
    required(path.password);
  });

  protected async signIn(event: Event): Promise<void> {
    event.preventDefault();
    this.message.set('');
    if (this.loginForm().invalid()) {
      this.message.set('Kullanıcı adı ve parolayı girin.');
      return;
    }
    await submit(this.loginForm, async () => {
      try {
        await this.session.login(this.credentials());
        await this.router.navigateByUrl('/orders');
      } catch (error) {
        this.message.set(error instanceof HttpErrorResponse && error.status === 401
          ? 'Kullanıcı adı veya parola hatalı.' : 'Oturum açılamadı. API bağlantısını kontrol edin.');
      }
    });
  }
}
