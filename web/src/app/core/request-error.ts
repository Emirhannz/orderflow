import { HttpErrorResponse } from '@angular/common/http';

export function requestError(error: unknown, fallback: string): string {
  if (error instanceof HttpErrorResponse) {
    if (error.status === 401) return 'Oturumunuz sona erdi. Yeniden giriş yapın.';
    if (typeof error.error?.detail === 'string') return error.error.detail;
  }
  return fallback;
}

export function faultField(error: unknown): string | null {
  if (error instanceof HttpErrorResponse && typeof error.error?.field === 'string') {
    return error.error.field;
  }
  return null;
}
