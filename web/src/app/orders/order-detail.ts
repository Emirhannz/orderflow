import { DatePipe } from '@angular/common';
import { HttpClient, httpResource } from '@angular/common/http';
import { Component, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { form, FormField, maxLength, required, submit } from '@angular/forms/signals';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { firstValueFrom, map } from 'rxjs';
import { channelLabels, orderLabels, Dispatch, OrderDetail } from '../core/models';
import { requestError } from '../core/request-error';

@Component({ imports: [DatePipe, FormField, RouterLink], templateUrl: './order-detail.html' })
export class OrderDetailPage {
  private readonly route = inject(ActivatedRoute);
  private readonly http = inject(HttpClient);
  private readonly id = toSignal(this.route.paramMap.pipe(map((params) => params.get('id'))));
  private readonly cancellation = signal({ reason: '' });
  protected readonly labels = orderLabels;
  protected readonly reservationLabels = { Active: 'Ayrıldı', Released: 'Bırakıldı', Shipped: 'Sevk edildi' };
  protected readonly channels = channelLabels;
  protected readonly order = httpResource<OrderDetail>(() => this.id() ? '/api/v1/orders/' + this.id() : undefined);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly result = signal('');
  protected readonly cancelForm = form(this.cancellation, (path) => {
    required(path.reason, { message: 'İptal gerekçesini yazın.' });
    maxLength(path.reason, 240, { message: 'Gerekçe en fazla 240 karakter olabilir.' });
  });

  protected readonly dispatchLabels = { Pending: 'Depo onayı bekleniyor', NeedsReview: 'İnceleme gerekli', Completed: 'Depoda doğrulandı' };
  protected readonly attemptLabels: Record<string, string> = {
    Started: 'İstek gönderiliyor', Timeout: 'Yanıt zaman aşımına uğradı', Network: 'Bağlantı kurulamadı',
    Confirmed: 'Depo sevki onayladı', LeaseExpired: 'Önceki iş kesildi', InvalidReceipt: 'Depo yanıtı doğrulanamadı',
  };

  constructor() {
    effect((onCleanup) => {
      if (this.order.hasValue() && this.order.value().dispatch?.state === 'Pending') {
        const timer = setInterval(() => this.order.reload(), 1000);
        onCleanup(() => clearInterval(timer));
      }
    });
  }

  protected async dispatch(action: 'send' | 'retry', dispatchId?: string): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    this.result.set('');
    try {
      const path = action === 'send'
        ? '/api/v1/orders/' + this.id() + '/dispatch'
        : '/api/v1/dispatches/' + dispatchId + '/retry';
      const response = await firstValueFrom(this.http.post<Dispatch>(path, {}));
      this.result.set(response.state === 'Completed' ? 'Depo sevki doğruladı.' : 'Gönderim depo kuyruğuna alındı.');
    } catch (error) {
      this.error.set(requestError(error, 'Depo işlemi tamamlanamadı.'));
    } finally {
      this.busy.set(false);
      this.order.reload();
    }
  }

  protected cancel(event: Event): void {
    event.preventDefault();
    void submit(this.cancelForm, async () => {
      if (await this.act('cancel', { reason: this.cancellation().reason })) {
        this.cancelForm().reset({ reason: '' });
      }
    });
  }

  protected async act(action: 'reserve' | 'cancel' | 'ship', body: object = {}): Promise<boolean> {
    if (this.busy()) return false;
    this.busy.set(true);
    this.error.set('');
    this.result.set('');
    try {
      const updated = await firstValueFrom(this.http.post<OrderDetail>(
        '/api/v1/orders/' + this.id() + '/' + action, body));
      this.order.set(updated);
      this.result.set(action === 'reserve' && updated.state === 'WaitingStock'
        ? 'Stok hâlâ yetersiz. Eksik miktarlar güncellendi.'
        : this.labels[updated.state] + '.');
      return true;
    } catch (error) {
      this.error.set(requestError(error, 'Sipariş işlemi tamamlanamadı.'));
      this.order.reload();
      return false;
    } finally {
      this.busy.set(false);
    }
  }
}
