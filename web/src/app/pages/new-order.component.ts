import { CurrencyPipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, computed, effect, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { CATEGORIES, category, normalizeProduct } from '../core/catalog';
import { errorMessage } from '../core/error';
import { IconComponent } from '../core/icon.component';
import { Order, Product } from '../core/models';

type Sort = 'name' | 'price-asc' | 'price-desc';

// Below this many we tell the customer stock is running out. Not the reorder point:
// that is a purchasing number and says nothing useful to a customer.
const FEW_LEFT = 5;

@Component({
  selector: 'app-new-order',
  imports: [CurrencyPipe, FormsModule, IconComponent],
  template: `
    <div class="page-head">
      <div>
        <h1>Butik</h1>
        <p>Udstyr til kontoret, sendt direkte fra vores lager.</p>
      </div>
    </div>

    @if (error()) { <p class="error"><app-icon name="alert" [size]="16" /> {{ error() }}</p> }

    <div class="shop-bar">
      <div class="search">
        <app-icon name="search" [size]="16" />
        <input placeholder="Søg i sortimentet…" [ngModel]="search()" (ngModelChange)="search.set($event)" />
      </div>
      <label class="check">
        <input type="checkbox" [ngModel]="inStockOnly()" (ngModelChange)="inStockOnly.set($event)" /> Kun på lager
      </label>
      <select [ngModel]="sort()" (ngModelChange)="sort.set($event)" aria-label="Sortering">
        <option value="name">Navn A-Å</option>
        <option value="price-asc">Pris, laveste først</option>
        <option value="price-desc">Pris, højeste først</option>
      </select>
    </div>

    <div class="chips">
      <button class="chip" [class.on]="!cat()" (click)="cat.set(null)">Alt</button>
      @for (c of shopCategories(); track c.code) {
        <button class="chip" [class.on]="cat() === c.code" [style.--h]="c.hue" (click)="cat.set(cat() === c.code ? null : c.code)">
          <app-icon [name]="c.icon" [size]="14" /> {{ c.label }}
        </button>
      }
    </div>

    <div class="order-layout">
      <div class="product-grid">
        @for (p of visible(); track p.id) {
          @let c = cat_(p.category);
          @let left = available(p);
          <div class="product-card" [class.out]="p.stockQuantity === 0">
            <div class="thumb" [style.--h]="c.hue">
              <app-icon [name]="c.icon" [size]="40" />
              @if (p.stockQuantity === 0) { <span class="tag out">Udsolgt</span> }
              @else if (p.stockQuantity <= fewLeft) { <span class="tag few">Kun {{ p.stockQuantity }} tilbage</span> }
            </div>
            <div>
              <div class="cat-label">{{ c.label }}</div>
              <div class="name">{{ p.name }}</div>
              @if (p.description) { <p class="desc">{{ p.description }}</p> }
            </div>
            <div class="meta">
              <span class="price">{{ p.price | currency: 'DKK' : 'symbol' : '1.0-2' : 'da' }}</span>
              <span class="sku">{{ p.sku }}</span>
            </div>
            @if (inCart(p) > 0) {
              <div class="qty wide">
                <button (click)="change(p, -1)" aria-label="Fjern én"><app-icon name="minus" [size]="14" /></button>
                <span>{{ inCart(p) }} i kurven</span>
                <button [disabled]="left === 0" (click)="change(p, 1)" aria-label="Tilføj én"><app-icon name="plus" [size]="14" /></button>
              </div>
            } @else {
              <button class="sm" [disabled]="left === 0" (click)="change(p, 1)">
                <app-icon name="bag" [size]="14" /> {{ p.stockQuantity === 0 ? 'Ikke på lager' : 'Læg i kurv' }}
              </button>
            }
          </div>
        } @empty {
          <div class="card empty" style="grid-column:1/-1">Ingen varer matcher din søgning.</div>
        }
      </div>

      <aside class="card cart">
        <div class="card-head">
          <b><app-icon name="bag" [size]="16" /> Kurv</b>
          @if (lines().length) { <button class="link" (click)="clear()">Tøm</button> }
          @else { <span class="muted">0 varer</span> }
        </div>
        <div class="items">
          @for (l of lines(); track l.product.id) {
            <div class="cart-item">
              <span class="mini-ico" [style.--h]="cat_(l.product.category).hue"><app-icon [name]="cat_(l.product.category).icon" [size]="14" /></span>
              <span class="n" [title]="l.product.name">{{ l.product.name }}</span>
              <span class="qty">
                <button (click)="change(l.product, -1)"><app-icon name="minus" [size]="12" /></button>
                <span>{{ l.quantity }}</span>
                <button [disabled]="available(l.product) === 0" (click)="change(l.product, 1)"><app-icon name="plus" [size]="12" /></button>
              </span>
              <b>{{ l.product.price * l.quantity | currency: 'DKK' : 'symbol' : '1.0-2' : 'da' }}</b>
            </div>
          } @empty {
            <div class="cart-empty">
              <app-icon name="bag" [size]="28" />
              <span>Kurven er tom.<br />Find noget i sortimentet til venstre.</span>
            </div>
          }
        </div>
        @if (lines().length) {
          <dl class="sums">
            <dt>{{ itemCount() }} varer</dt><dd>{{ total() | currency: 'DKK' : 'symbol' : '1.2-2' : 'da' }}</dd>
            <dt>Fragt</dt><dd>Gratis</dd>
            <dt class="muted">Heraf moms</dt><dd class="muted">{{ total() * 0.2 | currency: 'DKK' : 'symbol' : '1.2-2' : 'da' }}</dd>
          </dl>
        }
        <div class="total"><span>Total</span><span>{{ total() | currency: 'DKK' : 'symbol' : '1.2-2' : 'da' }}</span></div>
        <div class="go">
          <button [disabled]="lines().length === 0 || busy()" (click)="placeOrder()">
            {{ busy() ? 'Sender…' : 'Afgiv ordre' }}
          </button>
          <p class="muted fine">Varerne reserveres på lageret, så snart ordren er afgivet.</p>
        </div>
      </aside>
    </div>
  `,
})
export class NewOrderComponent implements OnInit {
  private http = inject(HttpClient);
  private router = inject(Router);
  private auth = inject(AuthService);

  readonly fewLeft = FEW_LEFT;
  protected cat_ = category;

  products = signal<Product[]>([]);
  // sku -> quantity. Only SKUs are kept, never prices: those always come fresh from the API.
  cart = signal<Record<string, number>>(this.restoreCart());
  search = signal('');
  cat = signal<string | null>(null);
  inStockOnly = signal(false);
  sort = signal<Sort>('name');
  busy = signal(false);
  error = signal('');

  // only show categories we actually sell something in
  shopCategories = computed(() => CATEGORIES.filter(c => this.products().some(p => p.category === c.code)));

  visible = computed(() => {
    const term = this.search().trim().toLowerCase();
    const list = this.products()
      .filter(p => !this.cat() || p.category === this.cat())
      .filter(p => !this.inStockOnly() || p.stockQuantity > 0)
      .filter(p => !term || p.name.toLowerCase().includes(term) || p.sku.toLowerCase().includes(term));
    const sort = this.sort();
    return [...list].sort((a, b) =>
      sort === 'price-asc' ? a.price - b.price : sort === 'price-desc' ? b.price - a.price : a.name.localeCompare(b.name, 'da'));
  });

  // cart joined with the products we have loaded; unknown SKUs (product removed) simply drop out
  lines = computed(() => {
    const bySku = new Map(this.products().map(p => [p.sku, p]));
    return Object.entries(this.cart())
      .map(([sku, quantity]) => ({ product: bySku.get(sku)!, quantity }))
      .filter(l => l.product);
  });
  itemCount = computed(() => this.lines().reduce((n, l) => n + l.quantity, 0));
  total = computed(() => this.lines().reduce((sum, l) => sum + l.product.price * l.quantity, 0));

  constructor() {
    effect(() => localStorage.setItem(this.cartKey(), JSON.stringify(this.cart())));
  }

  ngOnInit() {
    this.http.get<{ value: unknown[] }>('/odata/Products?$orderby=Name').subscribe({
      next: res => {
        this.products.set(res.value.map(normalizeProduct));
        // a saved cart may ask for more than is left now - trim it rather than fail at checkout
        this.cart.update(c => {
          const out: Record<string, number> = {};
          for (const p of this.products()) {
            const q = Math.min(c[p.sku] ?? 0, p.stockQuantity);
            if (q > 0) out[p.sku] = q;
          }
          return out;
        });
      },
      error: err => this.error.set(errorMessage(err)),
    });
  }

  inCart(p: Product) {
    return this.cart()[p.sku] ?? 0;
  }

  // Only a hint for the UI - stock can change before we submit, and the API
  // is what actually reserves it (and rejects the order if it's gone).
  available(p: Product) {
    return p.stockQuantity - this.inCart(p);
  }

  change(p: Product, delta: number) {
    this.cart.update(c => {
      const quantity = Math.min((c[p.sku] ?? 0) + delta, p.stockQuantity);
      const { [p.sku]: _, ...rest } = c;
      return quantity > 0 ? { ...rest, [p.sku]: quantity } : rest;
    });
  }

  clear() {
    this.cart.set({});
  }

  placeOrder() {
    this.busy.set(true);
    this.error.set('');
    const body = { lines: this.lines().map(l => ({ sku: l.product.sku, quantity: l.quantity })) };

    this.http.post<Order>('/api/orders', body).subscribe({
      next: order => {
        this.clear();
        this.router.navigate(['/orders'], { queryParams: { created: order.id } });
      },
      error: err => {
        this.error.set(errorMessage(err));
        this.busy.set(false);
      },
    });
  }

  // per user, so two people sharing a browser don't see each other's cart
  private cartKey() {
    return `lf_cart:${this.auth.email()}`;
  }

  private restoreCart(): Record<string, number> {
    try {
      const raw = JSON.parse(localStorage.getItem(this.cartKey()) ?? '{}');
      // it's user-editable storage, so only keep sane entries
      return Object.fromEntries(Object.entries(raw).filter(([, q]) => Number.isInteger(q) && (q as number) > 0)) as Record<string, number>;
    } catch {
      return {};
    }
  }
}
