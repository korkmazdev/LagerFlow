import { Routes } from '@angular/router';
import { authGuard } from './core/auth.guard';

export const routes: Routes = [
  { path: 'login', loadComponent: () => import('./pages/login.component').then(m => m.LoginComponent) },
  { path: 'register', loadComponent: () => import('./pages/register.component').then(m => m.RegisterComponent) },
  {
    path: '',
    canActivate: [authGuard],
    children: [
      { path: 'products', loadComponent: () => import('./pages/products.component').then(m => m.ProductsComponent) },
      { path: 'orders/new', loadComponent: () => import('./pages/new-order.component').then(m => m.NewOrderComponent) },
      { path: 'orders', loadComponent: () => import('./pages/orders.component').then(m => m.OrdersComponent) },
      { path: '', pathMatch: 'full', redirectTo: 'products' },
    ],
  },
  { path: '**', redirectTo: '' },
];
