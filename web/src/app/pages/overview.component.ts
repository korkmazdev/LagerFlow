import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { errorMessage } from '../core/error';
import { IconComponent } from '../core/icon.component';
import { Dashboard, AppNotification } from '../core/models';

@Component({
  selector: 'app-overview',
  imports: [CurrencyPipe, DatePipe, IconComponent, RouterLink],
  template: `
    <div class="page-head">
      <div>
        <h1>Oversigt</h1>
        <p>Status for lager, ordrer og integration.</p>
      </div>
      <div class="tools">
        <button class="ghost" (click)="load()"><app-icon name="refresh" [size]="16" /> Opdater</button>
      </div>
    </div>

    @if (error()) { <p class="error"><app-icon name="alert" [size]="16" /> {{ error() }}</p> }

    @if (data(); as d) {
      @if (d.openFailedImports > 0) {
        <a routerLink="/integration" class="banner">
          <app-icon name="plug" />
          <span><b>{{ d.openFailedImports }} ERP-ordre{{ d.openFailedImports === 1 ? '' : 'r' }}</b> kunne ikke importeres og venter på behandling.</span>
          <span class="go">Se dem →</span>
        </a>
      }

      <div class="stats">
        <div class="stat">
          <span class="ico green"><app-icon name="coins" /></span>
          <div><div class="label">Omsætning, 7 dage</div><div class="value">{{ d.revenueLast7Days | currency: 'DKK' : 'symbol' : '1.0-0' : 'da' }}</div></div>
        </div>
        <div class="stat">
          <span class="ico indigo"><app-icon name="cart" /></span>
          <div><div class="label">Ordrer i alt</div><div class="value">{{ d.orders.total }}</div></div>
        </div>
        <div class="stat">
          <span class="ico amber"><app-icon name="clock" /></span>
          <div><div class="label">Afventer behandling</div><div class="value">{{ d.orders.pending }}</div></div>
        </div>
        <div class="stat">
          <span class="ico" [class.red]="d.lowStock.length" [class.green]="!d.lowStock.length"><app-icon name="alert" /></span>
          <div><div class="label">Lav beholdning</div><div class="value">{{ d.lowStock.length }}</div></div>
        </div>
      </div>

      <div class="overview-grid">
        <div class="card">
          <div class="card-head">
            <b>Ordrer de sidste 7 dage</b>
            <span class="muted">Omsætning i alt {{ d.revenueTotal | currency: 'DKK' : 'symbol' : '1.0-0' : 'da' }}</span>
          </div>
          <div class="chart" role="img" [attr.aria-label]="'Ordrer per dag: ' + chartLabel()">
            @for (day of d.last7Days; track day.date) {
              <div class="bar-col" [title]="day.orders + ' ordrer · ' + (day.revenue | currency: 'DKK' : 'symbol' : '1.0-0' : 'da')">
                <span class="bar-value">{{ day.orders }}</span>
                <div class="bar"><span [style.height.%]="barHeight(day.orders)"></span></div>
                <span class="bar-label">{{ day.date | date: 'EEE' : undefined : 'da' }}</span>
              </div>
            }
          </div>
        </div>

        <div class="card">
          <div class="card-head"><b>Lav beholdning</b><a routerLink="/products">Alle produkter</a></div>
          @if (d.lowStock.length) {
            <ul class="list">
              @for (p of d.lowStock; track p.id) {
                <li>
                  <div><div class="cell-main">{{ p.name }}</div><span class="sku">{{ p.sku }}</span></div>
                  <span class="pill" [class.zero]="p.stockQuantity === 0">{{ p.stockQuantity === 0 ? 'Udsolgt' : p.stockQuantity + ' stk.' }}</span>
                </li>
              }
            </ul>
          } @else {
            <p class="empty">Alt er på lager 🎉</p>
          }
        </div>

        <div class="card">
          <div class="card-head"><b>Ordrestatus</b><a routerLink="/orders">Alle ordrer</a></div>
          <div class="status-bars">
            @for (s of statusRows(); track s.key) {
              <div class="status-row">
                <span class="badge" [attr.data-status]="s.key">{{ s.label }}</span>
                <div class="track"><span [attr.data-status]="s.key" [style.width.%]="s.pct"></span></div>
                <b>{{ s.count }}</b>
              </div>
            }
          </div>
        </div>

        <div class="card feed-card">
          <div class="card-head">
            <b>Seneste hændelser</b>
            <span class="muted small" title="Skrives af workeren, når den modtager events fra RabbitMQ">via RabbitMQ</span>
          </div>
          <ul class="feed">
            @for (n of feed(); track n.id) {
              <li [attr.data-kind]="n.kind">
                <span class="dot"></span>
                <div>
                  <div class="cell-main">{{ n.title }}</div>
                  <div class="cell-sub">
                    {{ n.kind === 'CustomerEmail' ? 'E-mail til ' + n.recipient : 'Lageradvarsel' }} ·
                    {{ n.createdAtUtc | date: 'd. MMM, HH:mm' : undefined : 'da' }}
                  </div>
                </div>
              </li>
            } @empty {
              <li class="empty">Ingen hændelser endnu.</li>
            }
          </ul>
        </div>
      </div>
    }
  `,
})
export class OverviewComponent implements OnInit {
  private http = inject(HttpClient);

  data = signal<Dashboard | null>(null);
  feed = signal<AppNotification[]>([]);
  error = signal('');

  private maxOrders = computed(() => Math.max(1, ...(this.data()?.last7Days.map(d => d.orders) ?? [1])));

  statusRows = computed(() => {
    const o = this.data()?.orders;
    if (!o) return [];
    const total = Math.max(1, o.total);
    return [
      { key: 'Pending', label: 'Afventer', count: o.pending },
      { key: 'Confirmed', label: 'Bekræftet', count: o.confirmed },
      { key: 'Shipped', label: 'Afsendt', count: o.shipped },
      { key: 'Cancelled', label: 'Annulleret', count: o.cancelled },
    ].map(r => ({ ...r, pct: (r.count / total) * 100 }));
  });

  chartLabel = computed(() => this.data()?.last7Days.map(d => d.orders).join(', ') ?? '');

  ngOnInit() {
    this.load();
  }

  load() {
    this.http.get<Dashboard>('/api/dashboard').subscribe({
      next: d => {
        this.data.set(d);
        this.error.set('');
      },
      error: err => this.error.set(errorMessage(err)),
    });
    this.http.get<AppNotification[]>('/api/notifications', { params: { take: 8 } }).subscribe(n => this.feed.set(n));
  }

  barHeight(n: number) {
    return n === 0 ? 2 : (n / this.maxOrders()) * 100;
  }
}
