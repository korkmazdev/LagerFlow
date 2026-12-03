import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AuthService } from '../core/auth.service';
import { errorMessage } from '../core/error';
import { Order, OrderStatus, PagedResult } from '../core/models';

@Component({
  selector: 'app-orders',
  imports: [FormsModule, CurrencyPipe, DatePipe],
  template: `
    <div class="toolbar">
      <h2>Ordrer <small>({{ total() }})</small></h2>
      <select [(ngModel)]="status" (ngModelChange)="page = 1; load()">
        <option value="">Alle statusser</option>
        @for (s of statuses; track s) { <option [value]="s">{{ s }}</option> }
      </select>
      <button class="secondary" (click)="load()">Opdater</button>
    </div>

    @if (error()) { <p class="error">{{ error() }}</p> }

    <table>
      <thead>
        <tr><th>Oprettet</th><th>Kunde</th><th>Kilde</th><th>Linjer</th><th class="num">Total</th><th>Status</th><th></th></tr>
      </thead>
      <tbody>
        @for (o of orders(); track o.id) {
          <tr>
            <td>{{ o.createdAtUtc | date: 'dd.MM.yyyy HH:mm' }}</td>
            <td>{{ o.customerEmail }}</td>
            <td>{{ o.source }}@if (o.externalId) { <small class="muted"> {{ o.externalId }}</small> }</td>
            <td>@for (l of o.lines; track l.sku) { <div>{{ l.quantity }} × {{ l.sku }}</div> }</td>
            <td class="num">{{ o.total | currency: 'DKK' : 'symbol' : '1.2-2' : 'da' }}</td>
            <td><span class="badge" [attr.data-status]="o.status">{{ o.status }}</span></td>
            <td class="actions">
              @if (auth.isAdmin() && o.status === 'Pending') { <button (click)="act(o, 'confirm')">Bekræft</button> }
              @if (auth.isAdmin() && o.status === 'Confirmed') { <button (click)="act(o, 'ship')">Afsend</button> }
              @if (o.status === 'Pending' || o.status === 'Confirmed') {
                <button class="danger" (click)="act(o, 'cancel')">Annuller</button>
              }
            </td>
          </tr>
        } @empty {
          <tr><td colspan="7" class="muted">Ingen ordrer.</td></tr>
        }
      </tbody>
    </table>

    <div class="pager">
      <button class="secondary" [disabled]="page <= 1" (click)="page = page - 1; load()">‹ Forrige</button>
      <span>Side {{ page }} af {{ pages() }}</span>
      <button class="secondary" [disabled]="page >= pages()" (click)="page = page + 1; load()">Næste ›</button>
    </div>
  `,
})
export class OrdersComponent implements OnInit {
  private http = inject(HttpClient);
  protected auth = inject(AuthService);

  readonly statuses: OrderStatus[] = ['Pending', 'Confirmed', 'Shipped', 'Cancelled'];
  private readonly pageSize = 15;

  orders = signal<Order[]>([]);
  total = signal(0);
  pages = signal(1);
  error = signal('');
  status: OrderStatus | '' = '';
  page = 1;

  ngOnInit() {
    this.load();
  }

  load() {
    let params = new HttpParams().set('page', this.page).set('pageSize', this.pageSize);
    if (this.status) params = params.set('status', this.status);

    this.http.get<PagedResult<Order>>('/api/orders', { params }).subscribe({
      next: res => {
        this.orders.set(res.items);
        this.total.set(res.totalCount);
        this.pages.set(Math.max(1, Math.ceil(res.totalCount / res.pageSize)));
        this.error.set('');
      },
      error: err => this.error.set(errorMessage(err)),
    });
  }

  act(order: Order, action: 'confirm' | 'ship' | 'cancel') {
    if (action === 'cancel' && !confirm('Annuller ordren? Varerne lægges tilbage på lager.')) return;

    this.http.post<Order>(`/api/orders/${order.id}/${action}`, null).subscribe({
      // update the row in place instead of reloading the whole page
      next: updated => this.orders.update(list => list.map(o => (o.id === updated.id ? updated : o))),
      error: err => this.error.set(errorMessage(err)),
    });
  }
}
