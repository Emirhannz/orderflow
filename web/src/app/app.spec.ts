import { provideHttpClient } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { App } from './app';
import { Session } from './core/session';

describe('Orderflow workspace', () => {
  it('shows the operations navigation for a signed-in operator', () => {
    TestBed.configureTestingModule({ imports: [App], providers: [provideHttpClient(), provideRouter([])] });
    const fixture = TestBed.createComponent(App);
    TestBed.inject(Session).operator.set({ username: 'operator' });
    fixture.detectChanges();
    const page: HTMLElement = fixture.nativeElement;
    expect(page.querySelector('nav')?.textContent).toContain('Siparişler');
    expect(page.querySelector('nav')?.textContent).toContain('Stok');
  });
});
