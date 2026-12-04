import { Combobox, ComboboxPopup, ComboboxWidget } from '@angular/aria/combobox';
import { Listbox, Option } from '@angular/aria/listbox';
import { OverlayModule } from '@angular/cdk/overlay';
import { DatePipe } from '@angular/common';
import { HttpClient, httpResource } from '@angular/common/http';
import { Component, computed, inject, signal } from '@angular/core';
import { form, FormField, max, maxLength, min, required, submit } from '@angular/forms/signals';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { Movement, movementLabels, Stock } from '../core/models';
import { faultField, requestError } from '../core/request-error';

@Component({
  imports: [Combobox, ComboboxPopup, ComboboxWidget, Listbox, Option, OverlayModule, DatePipe, FormField, RouterLink],
  templateUrl: './inventory.html',
})
export class InventoryPage {
  private readonly http = inject(HttpClient);
  private readonly receipt = signal({ sku: '', quantity: 1 as number | null, reference: '' });
  protected readonly labels = movementLabels;
  protected readonly products = httpResource<Stock[]>(() => '/api/v1/inventory');
  protected readonly selected = signal('');
  protected readonly movements = httpResource<Movement[]>(() => this.selected()
    ? '/api/v1/inventory/' + encodeURIComponent(this.selected()) + '/movements' : undefined);
  protected readonly search = signal('');
  protected readonly expanded = signal(false);
  protected readonly options = signal<string[]>([]);
  protected readonly error = signal('');
  protected readonly status = signal('');
  protected readonly choices = computed(() => {
    const term = this.search().trim().toLocaleLowerCase('tr');
    const products = this.products.hasValue() ? this.products.value() : [];
    return products.filter((product) => (product.sku + ' ' + product.product).toLocaleLowerCase('tr').includes(term));
  });

  protected readonly receiptForm = form(this.receipt, (path) => {
    required(path.sku, { message: 'Listeden bir ürün seçin.' });
    required(path.quantity, { message: 'Miktarı girin.' });
    min(path.quantity, 1, { message: 'Miktar en az 1 olabilir.' });
    max(path.quantity, 1_000_000, { message: 'Miktar en çok 1.000.000 olabilir.' });
    required(path.reference, { message: 'Teslimat referansını girin.' });
    maxLength(path.reference, 64, { message: 'Referans en fazla 64 karakter olabilir.' });
  });

  protected changeSearch(text: string): void {
    this.search.set(text);
    this.options.set([]);
    this.receipt.update((value) => ({ ...value, sku: '' }));
  }

  protected choose(trigger: HTMLInputElement): void {
    const sku = this.options()[0];
    if (sku) {
      this.search.set(sku);
      this.receipt.update((value) => ({ ...value, sku }));
    }
    this.expanded.set(false);
    trigger.focus();
  }

  protected save(event: Event): void {
    event.preventDefault();
    this.error.set('');
    this.status.set('');
    void submit(this.receiptForm, async () => {
      try {
        const data = this.receipt();
        const response = await firstValueFrom(this.http.post('/api/v1/inventory/receipts', data, { observe: 'response' }));
        this.status.set(response.status === 200 ? 'Bu teslimat zaten kayıtlı.' : 'Stok girişi kaydedildi.');
        this.receiptForm().reset({ sku: data.sku, quantity: 1, reference: '' });
        this.products.reload();
        if (this.selected() === data.sku) this.movements.reload();
        else this.selected.set(data.sku);
        return undefined;
      } catch (error) {
        const message = requestError(error, 'Stok girişi kaydedilemedi.');
        switch (faultField(error)) {
          case 'sku': return { kind: 'server', message, fieldTree: this.receiptForm.sku };
          case 'quantity': return { kind: 'server', message, fieldTree: this.receiptForm.quantity };
          case 'reference': return { kind: 'server', message, fieldTree: this.receiptForm.reference };
          default: this.error.set(message); return undefined;
        }
      }
    });
  }
}
