import { CurrencyPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { Router } from '@angular/router';
import { errorMessage } from '../core/error';
import { IconComponent } from '../core/icon.component';
import { Order, Product } from '../core/models';

interface CartLine {
  product: Product;
  quantity: number;
}

@Component({
  selector: 'app-new-order',
  imports: [CurrencyPipe, IconComponent],
  template: `
    <div class="page-head">
      <div>
        <h1>Ny ordre</h1>
        <p>Vælg varer og læg dem i kurven.</p>
      </div>
    </div>

    @if (error()) { <p class="error"><app-icon name="alert" [size]="16" /> {{ error() }}</p> }

    <div class="order-layout">
      <div class="product-grid">
        @for (p of products(); track p.id) {
          <div class="product-card" [class.out]="available(p) === 0">
            <div class="thumb"><app-icon name="box" [size]="32" /></div>
            <div>
              <div class="name">{{ p.name }}</div>
              <span class="sku">{{ p.sku }}</span>
            </div>
            <div class="meta">
              <span class="price">{{ p.price | currency: 'DKK' : 'symbol' : '1.0-2' : 'da' }}</span>
              <span class="muted">{{ available(p) > 0 ? available(p) + ' på lager' : 'Udsolgt' }}</span>
            </div>
            <button class="sm" [class.ghost]="inCart(p) > 0" [disabled]="available(p) === 0" (click)="add(p)">
              <app-icon name="plus" [size]="14" /> {{ inCart(p) > 0 ? 'Tilføj én mere' : 'Læg i kurv' }}
            </button>
          </div>
        }
      </div>

      <aside class="card cart">
        <div class="card-head"><b><app-icon name="bag" [size]="16" /> Kurv</b><span class="muted">{{ itemCount() }} varer</span></div>
        <div class="items">
          @for (l of cart(); track l.product.id) {
            <div class="cart-item">
              <span class="n">{{ l.product.name }}</span>
              <span class="qty">
                <button (click)="change(l.product, -1)"><app-icon name="minus" [size]="12" /></button>
                <span>{{ l.quantity }}</span>
                <button [disabled]="available(l.product) === 0" (click)="change(l.product, 1)"><app-icon name="plus" [size]="12" /></button>
              </span>
              <b>{{ l.product.price * l.quantity | currency: 'DKK' : 'symbol' : '1.0-2' : 'da' }}</b>
            </div>
          } @empty {
            <p class="muted" style="margin:0;text-align:center;padding:1rem 0">Kurven er tom.</p>
          }
        </div>
        <div class="total"><span>Total</span><span>{{ total() | currency: 'DKK' : 'symbol' : '1.2-2' : 'da' }}</span></div>
        <div class="go">
          <button [disabled]="cart().length === 0 || busy()" (click)="placeOrder()">
            {{ busy() ? 'Sender…' : 'Afgiv ordre' }}
          </button>
        </div>
      </aside>
    </div>
  `,
})
export class NewOrderComponent implements OnInit {
  private http = inject(HttpClient);
  private router = inject(Router);

  products = signal<Product[]>([]);
  cart = signal<CartLine[]>([]);
  busy = signal(false);
  error = signal('');

  itemCount = computed(() => this.cart().reduce((n, l) => n + l.quantity, 0));
  total = computed(() => this.cart().reduce((sum, l) => sum + l.product.price * l.quantity, 0));

  ngOnInit() {
    this.http.get<{ value: any[] }>('/odata/Products?$orderby=Name').subscribe({
      next: res =>
        this.products.set(res.value.map(r => ({ id: r.Id, sku: r.Sku, name: r.Name, price: r.Price, stockQuantity: r.StockQuantity }))),
      error: err => this.error.set(errorMessage(err)),
    });
  }

  inCart(p: Product) {
    return this.cart().find(l => l.product.id === p.id)?.quantity ?? 0;
  }

  // Only a hint for the UI - stock can change before we submit, and the API
  // is what actually reserves it (and rejects the order if it's gone).
  available(p: Product) {
    return p.stockQuantity - this.inCart(p);
  }

  add(p: Product) {
    this.change(p, 1);
  }

  change(p: Product, delta: number) {
    this.cart.update(lines => {
      const existing = lines.find(l => l.product.id === p.id);
      if (!existing) return delta > 0 ? [...lines, { product: p, quantity: delta }] : lines;
      const quantity = existing.quantity + delta;
      return quantity <= 0
        ? lines.filter(l => l !== existing)
        : lines.map(l => (l === existing ? { ...l, quantity } : l));
    });
  }

  placeOrder() {
    this.busy.set(true);
    this.error.set('');
    const body = { lines: this.cart().map(l => ({ sku: l.product.sku, quantity: l.quantity })) };

    this.http.post<Order>('/api/orders', body).subscribe({
      next: order => this.router.navigate(['/orders'], { queryParams: { created: order.id } }),
      error: err => {
        this.error.set(errorMessage(err));
        this.busy.set(false);
      },
    });
  }
}
