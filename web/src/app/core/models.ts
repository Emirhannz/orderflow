export type Channel = 'Web' | 'Marketplace';
export type OrderState = 'WaitingStock' | 'Reserved' | 'Cancelled' | 'Shipped' | 'DispatchPending';

export interface OrderSummary {
  id: string;
  channel: Channel;
  externalOrderId: string;
  state: OrderState;
  createdAt: string;
}

export interface OrderDetail extends OrderSummary {
  assessedAt: string | null;
  warehouseEnabled: boolean;
  dispatch: Dispatch | null;
  lines: {
    sku: string;
    product: string;
    quantity: number;
    availableAtAssessment: number | null;
    shortage: number | null;
    reservation: { quantity: number; state: 'Active' | 'Released' | 'Shipped' } | null;
  }[];
  events: { kind: string; actor: string; message: string; at: string }[];
}

export interface OrderPage {
  items: OrderSummary[];
  page: number;
  hasNext: boolean;
}

export interface Stock {
  sku: string;
  product: string;
  physical: number;
  reserved: number;
  available: number;
}

export interface Movement {
  id: string;
  orderId: string | null;
  receiptReference: string | null;
  kind: string;
  physicalDelta: number;
  reservedDelta: number;
  actor: string;
  at: string;
}

export const orderLabels: Record<OrderState, string> = {
  WaitingStock: 'Stok bekliyor',
  Reserved: 'Stok ayrıldı',
  Cancelled: 'İptal edildi',
  Shipped: 'Sevk edildi',
  DispatchPending: 'Depo onayı bekleniyor',
};

export const channelLabels: Record<Channel, string> = { Web: 'Web mağazası', Marketplace: 'Pazaryeri' };

export const movementLabels: Record<string, string> = {
  Opening: 'Başlangıç',
  Reserve: 'Stok ayırma',
  Release: 'Rezervasyon bırakma',
  Ship: 'Sevk',
  Receive: 'Stok girişi',
};

export interface Dispatch {
  id: string;
  orderId: string;
  state: 'Pending' | 'NeedsReview' | 'Completed';
  warehouseReference: string | null;
  shippedAt: string | null;
  lastResult: string | null;
  nextAttemptAt: string | null;
  attempts: { startedAt: string; finishedAt: string | null; result: string }[];
}
