import { HttpClient, HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { inject, Injectable, signal } from '@angular/core';
import { CanActivateFn, Router } from '@angular/router';
import { catchError, firstValueFrom, throwError } from 'rxjs';

interface Operator {
  username: string;
}

@Injectable({ providedIn: 'root' })
export class Session {
  private readonly http = inject(HttpClient);
  readonly operator = signal<Operator | null>(null);

  async restore(): Promise<boolean> {
    if (this.operator()) return true;
    try {
      this.operator.set(await firstValueFrom(this.http.get<Operator>('/api/v1/session')));
      await this.refreshToken();
      return true;
    } catch {
      this.operator.set(null);
      return false;
    }
  }

  async login(credentials: { username: string; password: string }): Promise<void> {
    await this.refreshToken();
    const operator = await firstValueFrom(this.http.post<Operator>('/api/v1/session/login', credentials));
    await this.refreshToken();
    this.operator.set(operator);
  }

  async logout(): Promise<void> {
    await firstValueFrom(this.http.post('/api/v1/session/logout', {}));
    this.operator.set(null);
  }

  private refreshToken(): Promise<unknown> {
    return firstValueFrom(this.http.get('/api/v1/session/csrf'));
  }
}

export const requireSession: CanActivateFn = async () => {
  const session = inject(Session);
  const router = inject(Router);
  return (await session.restore()) || router.createUrlTree(['/login']);
};

export const redirectExpiredSession: HttpInterceptorFn = (request, next) => {
  if (!request.url.startsWith('/api/v1/') || request.url.startsWith('/api/v1/session')) {
    return next(request);
  }
  const session = inject(Session);
  const router = inject(Router);
  return next(request).pipe(catchError((error: unknown) => {
    if (error instanceof HttpErrorResponse && error.status === 401) {
      session.operator.set(null);
      void router.navigateByUrl('/login');
    }
    return throwError(() => error);
  }));
};
