import { httpResource } from '@angular/common/http';
import { DatePipe } from '@angular/common';
import { Component, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { channelLabels, orderLabels, OrderPage } from '../core/models';

@Component({ imports: [RouterLink, DatePipe], templateUrl: './order-list.html' })
export class OrderList {
  protected readonly labels = orderLabels;
  protected readonly channels = channelLabels;
  protected readonly state = signal('');
  protected readonly channel = signal('');
  protected readonly sku = signal('');
  protected readonly page = signal(1);
  protected readonly orders = httpResource<OrderPage>(() => ({
    url: '/api/v1/orders',
    params: {
      page: this.page(),
      ...(this.state() ? { state: this.state() } : {}),
      ...(this.channel() ? { channel: this.channel() } : {}),
      ...(this.sku() ? { sku: this.sku() } : {}),
    },
  }));

  protected filter(event: Event): void {
    event.preventDefault();
    const data = new FormData(event.currentTarget as HTMLFormElement);
    this.page.set(1);
    this.state.set(String(data.get('state') ?? ''));
    this.channel.set(String(data.get('channel') ?? ''));
    this.sku.set(String(data.get('sku') ?? '').trim());
  }
}
