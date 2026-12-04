import { HttpErrorResponse, provideHttpClient } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Login } from './login';
import { faultField, requestError } from './request-error';

describe('Operator forms', () => {
  it('shows validation for an empty sign-in form', () => {
    TestBed.configureTestingModule({ imports: [Login], providers: [provideHttpClient(), provideRouter([])] });
    const fixture = TestBed.createComponent(Login);
    fixture.detectChanges();
    const page: HTMLElement = fixture.nativeElement;
    page.querySelector('form')?.dispatchEvent(new Event('submit', { cancelable: true }));
    fixture.detectChanges();
    expect(page.querySelector('[role="alert"]')?.textContent).toContain('Kullanıcı adı ve parolayı girin.');
  });

  it('keeps the server conflict message and the associated field', () => {
    const response = new HttpErrorResponse({
      status: 409, error: { field: 'reference', detail: 'Bu teslimat referansı başka bir içerikle kayıtlı.' },
    });
    expect(faultField(response)).toBe('reference');
    expect(requestError(response, 'İşlem başarısız.')).toBe('Bu teslimat referansı başka bir içerikle kayıtlı.');
  });
});
