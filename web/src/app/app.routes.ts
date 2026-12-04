import { Routes } from '@angular/router';
import { requireSession } from './core/session';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'orders' },
  { path: 'login', loadComponent: () => import('./core/login').then((m) => m.Login) },
  { path: 'orders', canActivate: [requireSession], loadComponent: () => import('./orders/order-list').then((m) => m.OrderList) },
  { path: 'orders/:id', canActivate: [requireSession], loadComponent: () => import('./orders/order-detail').then((m) => m.OrderDetailPage) },
  { path: 'inventory', canActivate: [requireSession], loadComponent: () => import('./inventory/inventory').then((m) => m.InventoryPage) },
  { path: '**', redirectTo: 'orders' },
];
