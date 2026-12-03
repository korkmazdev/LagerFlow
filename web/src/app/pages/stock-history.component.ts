import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, inject, input, OnInit, output, signal } from '@angular/core';
import { errorMessage } from '../core/error';
import { IconComponent } from '../core/icon.component';
import { Product, StockMovement } from '../core/models';

const REASONS: Record<StockMovement['reason'], { label: string; icon: string; cls: string }> = {
  Initial: { label: 'Startbeholdning', icon: 'box', cls: 'indigo' },
  Restock: { label: 'Varemodtagelse', icon: 'plus', cls: 'green' },
  OrderReserved: { label: 'Reserveret til ordre', icon: 'cart', cls: 'amber' },
  OrderCancelled: { label: 'Ordre annulleret', icon: 'refresh', cls: 'blue' },
};

/** Stock ledger for one product (admin). */
@Component({
  selector: 'app-stock-history',
  imports: [DatePipe, IconComponent],
  template: `
    <div class="backdrop side" (click)="closed.emit()">
      <aside class="drawer" (click)="$event.stopPropagation()">
        <header>
          <div>
            <h3>{{ product().name }}</h3>
            <span class="sku">{{ product().sku }}</span>
          </div>
          <button class="icon-btn" (click)="closed.emit()"><app-icon name="x" /></button>
        </header>
        <div class="body">
          <div class="stat" style="box-shadow:none">
            <span class="ico indigo"><app-icon name="layers" /></span>
            <div><div class="label">Nuværende beholdning</div><div class="value">{{ product().stockQuantity }} stk.</div></div>
          </div>

          <h4 style="margin:0">Lagerbevægelser</h4>
          @if (error()) { <p class="error">{{ error() }}</p> }

          <ul class="timeline">
            @for (m of movements(); track m.id) {
              <li>
                <span class="dot ico {{ reason(m).cls }}"><app-icon [name]="reason(m).icon" [size]="14" /></span>
                <div style="flex:1">
                  <div class="what">
                    {{ reason(m).label }}
                    <span class="delta" [class.up]="m.change > 0" [class.down]="m.change < 0">{{ m.change > 0 ? '+' : '' }}{{ m.change }}</span>
                  </div>
                  <div class="when">
                    {{ m.createdAtUtc | date: 'd. MMM yyyy, HH:mm' : undefined : 'da' }} · {{ m.createdBy }}
                    @if (m.orderId) { · ordre #{{ m.orderId.slice(0, 8) }} }
                  </div>
                </div>
                <span class="muted" style="font-size:.8rem">→ {{ m.stockAfter }}</span>
              </li>
            } @empty {
              <li class="muted">Ingen bevægelser endnu.</li>
            }
          </ul>
        </div>
      </aside>
    </div>
  `,
})
export class StockHistoryComponent implements OnInit {
  private http = inject(HttpClient);

  product = input.required<Product>();
  closed = output<void>();

  movements = signal<StockMovement[]>([]);
  error = signal('');
  reason = (m: StockMovement) => REASONS[m.reason];

  ngOnInit() {
    this.http.get<StockMovement[]>(`/api/products/${this.product().id}/movements`).subscribe({
      next: list => this.movements.set(list),
      error: err => this.error.set(errorMessage(err)),
    });
  }
}
