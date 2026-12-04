import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AuthService } from '../core/auth.service';
import { errorMessage } from '../core/error';
import { IconComponent } from '../core/icon.component';
import { BatchResult, Order, OrderStats, OrderStatus, PagedResult } from '../core/models';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { OrderDetailComponent } from './order-detail.component';
import { PickListComponent } from './pick-list.component';

const LABELS: Record<OrderStatus, string> = {
  Pending: 'Afventer',
  Confirmed: 'Bekræftet',
  Shipped: 'Afsendt',
  Cancelled: 'Annulleret',
};

@Component({
  selector: 'app-orders',
  imports: [CurrencyPipe, DatePipe, FormsModule, IconComponent, RouterLink, OrderDetailComponent, PickListComponent],
  template: `
    <div class="page-head">
      <div>
        <h1>Ordrer</h1>
        <p>{{ auth.can('orders.process') ? 'Alle ordrer fra webshop og ERP.' : 'Dine ordrer.' }}</p>
      </div>
      <div class="tools">
        <button class="ghost" (click)="refresh()"><app-icon name="refresh" [size]="16" /> Opdater</button>
        @if (staff()) {
          <button class="ghost" (click)="showPickList.set(true)"><app-icon name="clipboard" [size]="16" /> Plukliste</button>
        }
        <a routerLink="/orders/new"><button><app-icon name="plus" [size]="16" /> Ny ordre</button></a>
      </div>
    </div>

    @if (notice()) {
      <p class="success-msg"><app-icon name="check" [size]="16" /> {{ notice() }}</p>
    }

    @if (justCreated()) {
      <p class="success-msg"><app-icon name="check" [size]="16" /> Tak! Din ordre er modtaget, og varerne er reserveret.</p>
    }

    <div class="stats">
      <div class="stat">
        <span class="ico amber"><app-icon name="clock" /></span>
        <div><div class="label">Afventer</div><div class="value">{{ counts().Pending }}</div></div>
      </div>
      <div class="stat">
        <span class="ico blue"><app-icon name="check" /></span>
        <div><div class="label">Bekræftet</div><div class="value">{{ counts().Confirmed }}</div></div>
      </div>
      <div class="stat">
        <span class="ico green"><app-icon name="truck" /></span>
        <div><div class="label">Afsendt</div><div class="value">{{ counts().Shipped }}</div></div>
      </div>
      <div class="stat">
        <span class="ico red"><app-icon name="x" /></span>
        <div><div class="label">Annulleret</div><div class="value">{{ counts().Cancelled }}</div></div>
      </div>
    </div>

    @if (error()) {
      <p class="error"><app-icon name="alert" [size]="16" /> {{ error() }}</p>
    }

    <div class="card">
      <div class="card-head">
        <div class="tabs">
          <button [class.active]="status() === null" (click)="setStatus(null)">Alle<span class="count">{{ allCount() }}</span></button>
          @for (s of statuses; track s) {
            <button [class.active]="status() === s" (click)="setStatus(s)">{{ label(s) }}<span class="count">{{ counts()[s] }}</span></button>
          }
        </div>
        @if (staff()) {
          <div class="filters">
            <div class="search">
              <app-icon name="search" [size]="16" />
              <input placeholder="E-mail, ordrenr. eller #id…" [(ngModel)]="search" (ngModelChange)="searchChanged()" />
            </div>
            <select [(ngModel)]="source" (ngModelChange)="setStatus(status())" aria-label="Kilde">
              <option value="">Alle kilder</option>
              <option value="Api">Webshop</option>
              <option value="Erp">ERP</option>
            </select>
          </div>
        }
      </div>

      @if (selectedIds().size) {
        <div class="bulk-bar">
          <b>{{ selectedIds().size }} valgt</b>
          <button class="sm" [disabled]="busy()" (click)="confirmSelected()"><app-icon name="check" [size]="14" /> Bekræft valgte</button>
          <button class="ghost sm" (click)="selectedIds.set(emptySet())">Ryd valg</button>
        </div>
      }

      <table>
        <thead>
          <tr>
            @if (staff()) {
              <th class="tick"><input type="checkbox" [checked]="allPendingSelected()" [disabled]="!pendingOnPage().length"
                                      (change)="toggleAll()" title="Vælg alle afventende på siden" /></th>
            }
            <th>Ordre</th>
            @if (staff()) { <th>Kunde</th> }
            <th>Varer</th><th class="num">Total</th><th>Status</th><th></th>
          </tr>
        </thead>
        <tbody>
          @for (o of orders(); track o.id) {
            <tr class="clickable" [class.picked]="selectedIds().has(o.id)" (click)="selected.set(o.id)">
              @if (staff()) {
                <td class="tick" (click)="$event.stopPropagation()">
                  @if (o.status === 'Pending') {
                    <input type="checkbox" [checked]="selectedIds().has(o.id)" (change)="toggle(o.id)" />
                  }
                </td>
              }
              <td>
                <div class="cell-main">
                  <span class="source" [class.api]="o.source === 'Api'">{{ o.source === 'Erp' ? 'ERP' : 'Web' }}</span>
                  {{ o.externalId ?? '#' + o.id.slice(0, 8) }}
                </div>
                <div class="cell-sub">{{ o.createdAtUtc | date: 'd. MMM yyyy, HH:mm' : undefined : 'da' }}</div>
              </td>
              @if (staff()) { <td>{{ o.customerEmail }}</td> }
              <td>
                @for (l of o.lines; track l.sku) {
                  <div><span class="muted">{{ l.quantity }}×</span> <span class="sku">{{ l.sku }}</span></div>
                }
              </td>
              <td class="num"><b>{{ o.total | currency: 'DKK' : 'symbol' : '1.2-2' : 'da' }}</b></td>
              <td>
                <span class="badge" [attr.data-status]="o.status">{{ label(o.status) }}</span>
                @if (!staff() && o.status !== 'Cancelled') {
                  <!-- customers get a small tracker instead of having to know what "Bekræftet" means -->
                  <div class="track" [attr.data-step]="step(o.status)"><i></i><i></i><i></i></div>
                }
              </td>
              <td class="actions" (click)="$event.stopPropagation()">
                @if (auth.can('orders.process') && o.status === 'Pending') {
                  <button class="sm" (click)="act(o, 'confirm')"><app-icon name="check" [size]="14" /> Bekræft</button>
                }
                @if (auth.can('orders.process') && o.status === 'Confirmed') {
                  <button class="sm success" (click)="act(o, 'ship')"><app-icon name="truck" [size]="14" /> Afsend</button>
                }
                @if (o.status === 'Pending' || o.status === 'Confirmed') {
                  <button class="sm danger" (click)="act(o, 'cancel')">Annuller</button>
                }
              </td>
            </tr>
          } @empty {
            <tr><td colspan="7" class="empty">
              {{ search || source ? 'Ingen ordrer matcher din søgning.' : 'Ingen ordrer her endnu.' }}
            </td></tr>
          }
        </tbody>
      </table>

      <div class="pager">
        <span>Side {{ page() }} af {{ pages() }} · {{ total() }} ordrer</span>
        <div>
          <button class="ghost sm" [disabled]="page() <= 1" (click)="go(-1)">‹ Forrige</button>
          <button class="ghost sm" [disabled]="page() >= pages()" (click)="go(1)">Næste ›</button>
        </div>
      </div>
    </div>

    @if (selected(); as id) {
      <app-order-detail [orderId]="id" (closed)="selected.set(null)" />
    }

    @if (showPickList()) {
      <app-pick-list (closed)="showPickList.set(false)" />
    }
  `,
})
export class OrdersComponent implements OnInit {
  private http = inject(HttpClient);
  protected auth = inject(AuthService);

  readonly statuses: OrderStatus[] = ['Pending', 'Confirmed', 'Shipped', 'Cancelled'];
  private readonly pageSize = 12;

  orders = signal<Order[]>([]);
  total = signal(0);
  pages = signal(1);
  page = signal(1);
  status = signal<OrderStatus | null>(null);
  counts = signal<Record<OrderStatus, number>>({ Pending: 0, Confirmed: 0, Shipped: 0, Cancelled: 0 });
  allCount = signal(0);
  error = signal('');

  search = '';
  source: '' | 'Api' | 'Erp' = '';
  busy = signal(false);
  notice = signal('');
  showPickList = signal(false);
  selectedIds = signal(new Set<string>());
  staff = computed(() => this.auth.can('orders.process'));
  pendingOnPage = computed(() => this.orders().filter(o => o.status === 'Pending'));
  allPendingSelected = computed(() => {
    const pending = this.pendingOnPage();
    return pending.length > 0 && pending.every(o => this.selectedIds().has(o.id));
  });
  private searchTimer?: ReturnType<typeof setTimeout>;

  selected = signal<string | null>(null);
  justCreated = signal(!!inject(ActivatedRoute).snapshot.queryParamMap.get('created'));

  label = (s: OrderStatus) => LABELS[s];
  emptySet = () => new Set<string>();
  step = (s: OrderStatus) => (s === 'Pending' ? 1 : s === 'Confirmed' ? 2 : 3);

  ngOnInit() {
    this.refresh();
  }

  refresh() {
    this.load();
    this.loadCounts();
  }

  setStatus(s: OrderStatus | null) {
    this.status.set(s);
    this.page.set(1);
    this.selectedIds.set(new Set());
    this.load();
  }

  // wait until the user stops typing instead of firing a request per key
  searchChanged() {
    clearTimeout(this.searchTimer);
    this.searchTimer = setTimeout(() => this.setStatus(this.status()), 300);
  }

  toggle(id: string) {
    this.selectedIds.update(set => {
      const next = new Set(set);
      next.has(id) ? next.delete(id) : next.add(id);
      return next;
    });
  }

  toggleAll() {
    const ids = this.pendingOnPage().map(o => o.id);
    this.selectedIds.set(this.allPendingSelected() ? new Set() : new Set(ids));
  }

  confirmSelected() {
    this.busy.set(true);
    this.http.post<BatchResult[]>('/api/orders/confirm', { ids: [...this.selectedIds()] }).subscribe({
      next: results => {
        const ok = results.filter(r => r.succeeded).length;
        const failed = results.length - ok;
        this.notice.set(`${ok} ordrer bekræftet` + (failed ? `, ${failed} kunne ikke bekræftes (status ændret i mellemtiden).` : '.'));
        this.selectedIds.set(new Set());
        this.busy.set(false);
        this.refresh();
      },
      error: err => {
        this.error.set(errorMessage(err));
        this.busy.set(false);
      },
    });
  }

  go(delta: number) {
    this.page.update(p => p + delta);
    this.selectedIds.set(new Set());
    this.load();
  }

  load() {
    let params = new HttpParams().set('page', this.page()).set('pageSize', this.pageSize);
    const s = this.status();
    if (s) params = params.set('status', s);
    if (this.search.trim()) params = params.set('search', this.search.trim());
    if (this.source) params = params.set('source', this.source);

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

  private loadCounts() {
    // one GROUP BY on the server (scoped to the user's own orders unless admin)
    this.http.get<OrderStats>('/api/orders/stats').subscribe(st => {
      this.allCount.set(st.total);
      this.counts.set({ Pending: st.pending, Confirmed: st.confirmed, Shipped: st.shipped, Cancelled: st.cancelled });
    });
  }

  act(order: Order, action: 'confirm' | 'ship' | 'cancel') {
    if (action === 'cancel' && !confirm('Annuller ordren? Varerne lægges tilbage på lager.')) return;

    this.http.post<Order>(`/api/orders/${order.id}/${action}`, null).subscribe({
      next: updated => {
        // update the row in place instead of reloading the page
        this.orders.update(list => list.map(o => (o.id === updated.id ? updated : o)));
        this.loadCounts();
      },
      error: err => this.error.set(errorMessage(err)),
    });
  }
}
