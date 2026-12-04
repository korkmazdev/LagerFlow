import { CurrencyPipe, DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, inject, input, OnInit, output, signal } from '@angular/core';
import { AuthService } from '../core/auth.service';
import { errorMessage } from '../core/error';
import { IconComponent } from '../core/icon.component';
import { Order } from '../core/models';

/** Side panel with the full order. Loads it fresh from GET /api/orders/{id}. */
@Component({
  selector: 'app-order-detail',
  imports: [CurrencyPipe, DatePipe, IconComponent],
  template: `
    <div class="backdrop side" (click)="closed.emit()">
      <aside class="drawer" (click)="$event.stopPropagation()">
        <header>
          <h3>Ordre {{ order()?.externalId ?? '#' + orderId().slice(0, 8) }}</h3>
          <button class="icon-btn" (click)="closed.emit()"><app-icon name="x" /></button>
        </header>

        @if (error()) {
          <div class="body"><p class="error">{{ error() }}</p></div>
        } @else if (order(); as o) {
          <div class="body">
            @if (o.status === 'Cancelled') {
              <p class="cancel-note"><app-icon name="x" [size]="16" /> Ordren er annulleret, og varerne er lagt tilbage på lager.</p>
            } @else {
              <!-- We only store the current status, not when each step happened, so the steps have no times. -->
              <ol class="steps">
                @for (s of steps; track s.status; let i = $index) {
                  <li [class.done]="i < stepIndex(o)" [class.now]="i === stepIndex(o)">
                    <span class="dot"><app-icon [name]="s.icon" [size]="14" /></span>
                    <span>{{ s.label }}</span>
                  </li>
                }
              </ol>
            }
            <dl class="kv">
              <dt>Status</dt><dd><span class="badge" [attr.data-status]="o.status">{{ labels[o.status] }}</span></dd>
              <dt>Kunde</dt><dd>{{ o.customerEmail }}</dd>
              <dt>Kilde</dt><dd>{{ o.source === 'Erp' ? 'ERP-import' : 'Webshop' }}</dd>
              <dt>Oprettet</dt><dd>{{ o.createdAtUtc | date: 'd. MMMM yyyy, HH:mm' : undefined : 'da' }}</dd>
              <dt>Ordre-id</dt><dd><code style="font-size:.75rem">{{ o.id }}</code></dd>
            </dl>

            <div class="lines">
              <table>
                <thead><tr><th>Vare</th>@if (staff()) { <th>Plads</th> }<th class="num">Antal</th><th class="num">Stk.pris</th><th class="num">Beløb</th></tr></thead>
                <tbody>
                  @for (l of o.lines; track l.sku) {
                    <tr>
                      <td>
                        <div class="cell-main">{{ l.name ?? l.sku }}</div>
                        <span class="sku">{{ l.sku }}</span>
                      </td>
                      @if (staff()) { <td><span class="loc">{{ l.location ?? '–' }}</span></td> }
                      <td class="num">{{ l.quantity }}</td>
                      <td class="num">{{ l.unitPrice | currency: 'DKK' : 'symbol' : '1.2-2' : 'da' }}</td>
                      <td class="num">{{ l.unitPrice * l.quantity | currency: 'DKK' : 'symbol' : '1.2-2' : 'da' }}</td>
                    </tr>
                  }
                </tbody>
                <tfoot><tr><td [attr.colspan]="staff() ? 4 : 3">Total</td><td class="num">{{ o.total | currency: 'DKK' : 'symbol' : '1.2-2' : 'da' }}</td></tr></tfoot>
              </table>
            </div>
            <p class="muted" style="margin:0;font-size:.8rem">
              Priserne er låst på bestillingstidspunktet og ændres ikke, hvis produktets pris ændres senere.
            </p>
          </div>
        }
      </aside>
    </div>
  `,
})
export class OrderDetailComponent implements OnInit {
  private http = inject(HttpClient);

  orderId = input.required<string>();
  closed = output<void>();

  order = signal<Order | null>(null);
  error = signal('');
  // where the stock sits is only interesting for the people picking it
  protected staff = () => this.auth.can('orders.process');
  private auth = inject(AuthService);

  readonly steps = [
    { status: 'Pending', label: 'Modtaget', icon: 'clock' },
    { status: 'Confirmed', label: 'Bekræftet', icon: 'check' },
    { status: 'Picked', label: 'Pakkes', icon: 'package' },
    { status: 'Shipped', label: 'Afsendt', icon: 'truck' },
  ];
  // "Pakkes" is not a status of its own: a confirmed order is on the pick list, i.e. being packed
  stepIndex(o: Order) {
    return o.status === 'Pending' ? 0 : o.status === 'Confirmed' ? 2 : 3;
  }

  readonly labels = { Pending: 'Afventer', Confirmed: 'Bekræftet', Shipped: 'Afsendt', Cancelled: 'Annulleret' };

  ngOnInit() {
    this.http.get<Order>(`/api/orders/${this.orderId()}`).subscribe({
      next: o => this.order.set(o),
      error: err => this.error.set(errorMessage(err)),
    });
  }
}
