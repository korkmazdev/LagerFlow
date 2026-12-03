import { Routes } from '@angular/router';
import { adminGuard, authGuard, homeRedirect } from './core/auth.guard';

export const routes: Routes = [
  { path: 'login', loadComponent: () => import('./pages/login.component').then(m => m.LoginComponent) },
  { path: 'register', loadComponent: () => import('./pages/register.component').then(m => m.RegisterComponent) },
  {
    path: '',
    canActivate: [authGuard],
    children: [
      { path: 'overview', canActivate: [adminGuard], loadComponent: () => import('./pages/overview.component').then(m => m.OverviewComponent) },
      { path: 'products', loadComponent: () => import('./pages/products.component').then(m => m.ProductsComponent) },
      { path: 'orders/new', loadComponent: () => import('./pages/new-order.component').then(m => m.NewOrderComponent) },
      { path: 'orders', loadComponent: () => import('./pages/orders.component').then(m => m.OrdersComponent) },
      { path: 'integration', canActivate: [adminGuard], loadComponent: () => import('./pages/integration.component').then(m => m.IntegrationComponent) },
      { path: '', pathMatch: 'full', redirectTo: homeRedirect },
    ],
  },
  { path: '**', redirectTo: '' },
];
