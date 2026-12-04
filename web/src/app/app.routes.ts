import { Routes } from '@angular/router';
import { authGuard, homeRedirect, requires } from './core/auth.guard';

export const routes: Routes = [
  { path: 'login', loadComponent: () => import('./pages/login.component').then(m => m.LoginComponent) },
  { path: 'register', loadComponent: () => import('./pages/register.component').then(m => m.RegisterComponent) },
  {
    path: '',
    canActivate: [authGuard],
    children: [
      { path: 'overview', canActivate: [requires('dashboard.view')], loadComponent: () => import('./pages/overview.component').then(m => m.OverviewComponent) },
      { path: 'products', canActivate: [requires('dashboard.view')], loadComponent: () => import('./pages/products.component').then(m => m.ProductsComponent) },
      { path: 'orders/new', loadComponent: () => import('./pages/new-order.component').then(m => m.NewOrderComponent) },
      { path: 'orders', loadComponent: () => import('./pages/orders.component').then(m => m.OrdersComponent) },
      { path: 'integration', canActivate: [requires('integration.manage')], loadComponent: () => import('./pages/integration.component').then(m => m.IntegrationComponent) },
      { path: 'users', canActivate: [requires('users.manage')], loadComponent: () => import('./pages/users.component').then(m => m.UsersComponent) },
      { path: 'security-log', canActivate: [requires('users.manage')], loadComponent: () => import('./pages/security-log.component').then(m => m.SecurityLogComponent) },
      { path: 'account', loadComponent: () => import('./pages/account.component').then(m => m.AccountComponent) },
      { path: '', pathMatch: 'full', redirectTo: homeRedirect },
    ],
  },
  { path: '**', redirectTo: '' },
];
