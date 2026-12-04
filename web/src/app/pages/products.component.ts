import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AuthService } from '../core/auth.service';
import { CATEGORIES, category, download, normalizeProduct, STOCK_LABEL, stockStatus, StockStatus, toCsv } from '../core/catalog';
import { errorMessage } from '../core/error';
import { IconComponent } from '../core/icon.component';
import { Product } from '../core/models';
import { ProductFormComponent, RestockComponent } from './product-dialogs.component';
import { StockHistoryComponent } from './stock-history.component';

interface ODataResponse<T> {
  value: T[];
}

type SortKey = 'name' | 'sku' | 'location' | 'price' | 'stock';

@Component({
  selector: 'app-products',
  imports: [FormsModule, CurrencyPipe, DecimalPipe, IconComponent, ProductFormComponent, RestockComponent, StockHistoryComponent],
  template: `
    <div class="page-head">
      <div>
        <h1>Produkter</h1>
        <p>Sortiment, lagerplaceringer og genbestillingspunkter.</p>
      </div>
      <div class="tools">
        <button class="ghost" (click)="exportCsv()" title="Hent den viste liste som CSV">
          <app-icon name="download" [size]="16" /> Eksportér
        </button>
        @if (auth.can('catalog.manage')) {
          <button (click)="dialog.set({ kind: 'create' })"><app-icon name="plus" [size]="16" /> Nyt produkt</button>
        }
      </div>
    </div>

    <div class="stats">
      <div class="stat">
        <span class="ico indigo"><app-icon name="box" /></span>
        <div><div class="label">Varenumre</div><div class="value">{{ all().length }}</div></div>
      </div>
      <div class="stat">
        <span class="ico blue"><app-icon name="layers" /></span>
        <div><div class="label">Enheder på lager</div><div class="value">{{ totalUnits() | number: '1.0-0' : 'da' }}</div></div>
      </div>
      <div class="stat">
        <span class="ico green"><app-icon name="coins" /></span>
        <div><div class="label">Lagerværdi</div><div class="value">{{ stockValue() | currency: 'DKK' : 'symbol' : '1.0-0' : 'da' }}</div></div>
      </div>
      <button class="stat clickable" [class.on]="status() === 'reorder'" (click)="toggleReorder()"
              title="Vis varer under genbestillingspunktet">
        <span class="ico" [class.red]="reorderCount() > 0" [class.green]="reorderCount() === 0"><app-icon name="alert" /></span>
        <div>
          <div class="label">Skal genbestilles</div>
          <div class="value">{{ reorderCount() }} @if (outCount()) { <small class="out-note">{{ outCount() }} udsolgt</small> }</div>
        </div>
      </button>
    </div>

    @if (error()) {
      <p class="error"><app-icon name="alert" [size]="16" /> {{ error() }}</p>
    }

    <div class="card">
      <div class="card-head wrap">
        <div class="search">
          <app-icon name="search" [size]="16" />
          <input placeholder="Søg på navn, SKU eller placering…" [ngModel]="search()" (ngModelChange)="search.set($event)" />
        </div>
        <div class="seg">
          <button [class.on]="status() === 'all'" (click)="status.set('all')">Alle</button>
          <button [class.on]="status() === 'reorder'" (click)="status.set('reorder')">Genbestil</button>
          <button [class.on]="status() === 'out'" (click)="status.set('out')">Udsolgt</button>
        </div>
      </div>

      <div class="chips">
        <button class="chip" [class.on]="!cat()" (click)="cat.set(null)">Alle kategorier <span>{{ all().length }}</span></button>
        @for (c of categories; track c.code) {
          @if (countByCategory()[c.code]) {
            <button class="chip" [class.on]="cat() === c.code" [style.--h]="c.hue" (click)="cat.set(cat() === c.code ? null : c.code)">
              <app-icon [name]="c.icon" [size]="14" /> {{ c.label }} <span>{{ countByCategory()[c.code] }}</span>
            </button>
          }
        }
      </div>

      <table>
        <thead>
          <tr>
            <th class="sortable" (click)="sortBy('name')">Produkt {{ arrow('name') }}</th>
            <th class="sortable" (click)="sortBy('sku')">SKU {{ arrow('sku') }}</th>
            <th class="sortable" (click)="sortBy('location')">Placering {{ arrow('location') }}</th>
            <th class="num sortable" (click)="sortBy('price')">Pris {{ arrow('price') }}</th>
            <th class="num sortable" (click)="sortBy('stock')">Beholdning {{ arrow('stock') }}</th>
            <th>Status</th>
            @if (auth.can('stock.manage')) { <th></th> }
          </tr>
        </thead>
        <tbody>
          @for (p of visible(); track p.id) {
            @let c = cat_(p.category);
            @let st = status_(p);
            <tr>
              <td>
                <div class="product-cell">
                  <span class="cat-ico" [style.--h]="c.hue" [title]="c.label"><app-icon [name]="c.icon" [size]="16" /></span>
                  <div>
                    <div class="cell-main">{{ p.name }}</div>
                    <div class="cell-sub">{{ c.label }}</div>
                  </div>
                </div>
              </td>
              <td><span class="sku">{{ p.sku }}</span></td>
              <td>
                @if (p.location) { <span class="loc"><app-icon name="pin" [size]="12" /> {{ p.location }}</span> }
                @else { <span class="muted">–</span> }
              </td>
              <td class="num">{{ p.price | currency: 'DKK' : 'symbol' : '1.2-2' : 'da' }}</td>
              <td class="num">
                <div class="stock" [class.low]="st !== 'ok'" [title]="'Genbestillingspunkt: ' + p.reorderPoint + ' stk.'">
                  <div class="meter" [class.low]="st !== 'ok'" [class.mid]="st === 'ok' && p.stockQuantity < p.reorderPoint * 2">
                    <span [style.width.%]="meter(p)"></span>
                    @if (p.reorderPoint > 0) { <i></i> }
                  </div>
                  <b>{{ p.stockQuantity }}</b>
                </div>
              </td>
              <td><span class="badge" [attr.data-stock]="st">{{ label[st] }}</span></td>
              @if (auth.can('stock.manage')) {
                <td class="actions">
                  <button class="ghost sm" title="Lagerhistorik" (click)="dialog.set({ kind: 'history', product: p })"><app-icon name="history" [size]="14" /></button>
                  @if (auth.can('catalog.manage')) {
                    <button class="ghost sm" title="Rediger" (click)="dialog.set({ kind: 'edit', product: p })"><app-icon name="edit" [size]="14" /></button>
                  }
                  <button class="ghost sm" (click)="dialog.set({ kind: 'restock', product: p })"><app-icon name="plus" [size]="14" /> Lager</button>
                </td>
              }
            </tr>
          } @empty {
            <tr><td colspan="7" class="empty">Ingen produkter matcher dine filtre.</td></tr>
          }
        </tbody>
      </table>
      <div class="table-foot muted">Viser {{ visible().length }} af {{ all().length }} varer</div>
    </div>

    @switch (dialog()?.kind) {
      @case ('create') { <app-product-form (saved)="afterSave()" (closed)="dialog.set(null)" /> }
      @case ('edit') { <app-product-form [product]="dialog()!.product!" (saved)="afterSave()" (closed)="dialog.set(null)" /> }
      @case ('history') { <app-stock-history [product]="dialog()!.product!" (closed)="dialog.set(null)" /> }
      @case ('restock') { <app-restock [product]="dialog()!.product!" (saved)="afterSave()" (closed)="dialog.set(null)" /> }
    }
  `,
})
export class ProductsComponent implements OnInit {
  private http = inject(HttpClient);
  protected auth = inject(AuthService);

  readonly categories = CATEGORIES;
  readonly label = STOCK_LABEL;
  protected cat_ = category;
  protected status_ = stockStatus;

  all = signal<Product[]>([]);
  error = signal('');
  search = signal('');
  cat = signal<string | null>(null);
  status = signal<'all' | 'reorder' | 'out'>('all');
  sort = signal<{ key: SortKey; dir: 1 | -1 }>({ key: 'name', dir: 1 });

  totalUnits = computed(() => this.all().reduce((sum, p) => sum + p.stockQuantity, 0));
  stockValue = computed(() => this.all().reduce((sum, p) => sum + p.stockQuantity * p.price, 0));
  reorderCount = computed(() => this.all().filter(p => stockStatus(p) !== 'ok').length);
  outCount = computed(() => this.all().filter(p => stockStatus(p) === 'out').length);
  countByCategory = computed(() => {
    const counts: Record<string, number> = {};
    for (const p of this.all()) counts[p.category] = (counts[p.category] ?? 0) + 1;
    return counts;
  });

  // The whole catalogue is a few hundred rows at most, so we load it once and filter in the
  // browser: instant feedback while typing, and the stat cards always show the full picture.
  // If it grows past that, the filters can move back into the OData query.
  visible = computed(() => {
    const term = this.search().trim().toLowerCase();
    const { key, dir } = this.sort();
    return this.all()
      .filter(p => !this.cat() || p.category === this.cat())
      .filter(p => {
        const st: StockStatus = stockStatus(p);
        return this.status() === 'all' || (this.status() === 'out' ? st === 'out' : st !== 'ok');
      })
      .filter(p => !term || [p.name, p.sku, p.location ?? ''].some(v => v.toLowerCase().includes(term)))
      .sort((a, b) => dir * compare(a, b, key));
  });

  ngOnInit() {
    this.load();
  }

  load() {
    const params = new HttpParams().set('$orderby', 'Name');
    this.http.get<ODataResponse<unknown>>('/odata/Products', { params }).subscribe({
      next: res => {
        this.all.set(res.value.map(normalizeProduct));
        this.error.set('');
      },
      error: err => this.error.set(errorMessage(err)),
    });
  }

  // a full bar is 3x the reorder point, so the marker sits at a third
  meter(p: Product) {
    const full = Math.max(p.reorderPoint * 3, 1);
    return Math.max(4, Math.min(100, (p.stockQuantity / full) * 100));
  }

  sortBy(key: SortKey) {
    const cur = this.sort();
    this.sort.set({ key, dir: cur.key === key ? (cur.dir === 1 ? -1 : 1) : 1 });
  }

  arrow(key: SortKey) {
    const cur = this.sort();
    return cur.key !== key ? '' : cur.dir === 1 ? '↑' : '↓';
  }

  toggleReorder() {
    this.status.set(this.status() === 'reorder' ? 'all' : 'reorder');
  }

  exportCsv() {
    const rows = [
      ['SKU', 'Navn', 'Kategori', 'Placering', 'Pris', 'Beholdning', 'Genbestillingspunkt', 'Status'],
      ...this.visible().map(p => [
        p.sku, p.name, category(p.category).label, p.location, p.price.toFixed(2).replace('.', ','),
        p.stockQuantity, p.reorderPoint, STOCK_LABEL[stockStatus(p)],
      ]),
    ];
    download(`lagerflow-produkter-${new Date().toISOString().slice(0, 10)}.csv`, toCsv(rows));
  }

  dialog = signal<{ kind: 'create' | 'edit' | 'restock' | 'history'; product?: Product } | null>(null);

  afterSave() {
    this.dialog.set(null);
    this.load();
  }
}

function compare(a: Product, b: Product, key: SortKey): number {
  switch (key) {
    case 'price': return a.price - b.price;
    case 'stock': return a.stockQuantity - b.stockQuantity;
    case 'sku': return a.sku.localeCompare(b.sku);
    // products without a shelf go last, like on the pick list
    case 'location': return (a.location ?? '~').localeCompare(b.location ?? '~');
    default: return a.name.localeCompare(b.name, 'da');
  }
}
