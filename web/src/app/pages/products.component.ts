import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Component, computed, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AuthService } from '../core/auth.service';
import { errorMessage } from '../core/error';
import { IconComponent } from '../core/icon.component';
import { Product } from '../core/models';
import { ProductFormComponent, RestockComponent } from './product-dialogs.component';
import { StockHistoryComponent } from './stock-history.component';

interface ODataResponse<T> {
  '@odata.count'?: number;
  value: T[];
}

const LOW_STOCK = 10;
const METER_FULL = 60; // stock level that fills the bar completely

@Component({
  selector: 'app-products',
  imports: [FormsModule, CurrencyPipe, DecimalPipe, IconComponent, ProductFormComponent, RestockComponent, StockHistoryComponent],
  template: `
    <div class="page-head">
      <div>
        <h1>Produkter</h1>
        <p>Overblik over sortiment og lagerbeholdning.</p>
      </div>
      @if (auth.can('catalog.manage')) {
        <div class="tools">
          <button (click)="dialog.set({ kind: 'create' })"><app-icon name="plus" [size]="16" /> Nyt produkt</button>
        </div>
      }
    </div>

    <div class="stats">
      <div class="stat">
        <span class="ico indigo"><app-icon name="box" /></span>
        <div><div class="label">Produkter</div><div class="value">{{ all().length }}</div></div>
      </div>
      <div class="stat">
        <span class="ico blue"><app-icon name="layers" /></span>
        <div><div class="label">Enheder på lager</div><div class="value">{{ totalUnits() | number: '1.0-0' : 'da' }}</div></div>
      </div>
      <div class="stat">
        <span class="ico green"><app-icon name="coins" /></span>
        <div><div class="label">Lagerværdi</div><div class="value">{{ stockValue() | currency: 'DKK' : 'symbol' : '1.0-0' : 'da' }}</div></div>
      </div>
      <div class="stat">
        <span class="ico" [class.red]="lowCount() > 0" [class.green]="lowCount() === 0"><app-icon name="alert" /></span>
        <div><div class="label">Lav beholdning</div><div class="value">{{ lowCount() }}</div></div>
      </div>
    </div>

    @if (error()) {
      <p class="error"><app-icon name="alert" [size]="16" /> {{ error() }}</p>
    }

    <div class="card">
      <div class="card-head">
        <div class="search">
          <app-icon name="search" [size]="16" />
          <input placeholder="Søg på navn eller SKU…" [(ngModel)]="search" (ngModelChange)="load()" />
        </div>
        <label class="check">
          <input type="checkbox" [(ngModel)]="lowStockOnly" (ngModelChange)="load()" /> Kun lav beholdning
        </label>
      </div>

      <table>
        <thead>
          <tr>
            <th>Produkt</th>
            <th>SKU</th>
            <th class="num">Pris</th>
            <th class="num">Beholdning</th>
            @if (auth.can('stock.manage')) { <th></th> }
          </tr>
        </thead>
        <tbody>
          @for (p of products(); track p.id) {
            <tr>
              <td><div class="cell-main">{{ p.name }}</div></td>
              <td><span class="sku">{{ p.sku }}</span></td>
              <td class="num">{{ p.price | currency: 'DKK' : 'symbol' : '1.2-2' : 'da' }}</td>
              <td class="num">
                <div class="stock" [class.low]="p.stockQuantity < lowStock">
                  <div class="meter" [class.low]="p.stockQuantity < lowStock" [class.mid]="p.stockQuantity >= lowStock && p.stockQuantity < lowStock * 2">
                    <span [style.width.%]="meter(p.stockQuantity)"></span>
                  </div>
                  <b>{{ p.stockQuantity }}</b>
                </div>
              </td>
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
            <tr><td colspan="5" class="empty">Ingen produkter matcher din søgning.</td></tr>
          }
        </tbody>
      </table>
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

  readonly lowStock = LOW_STOCK;
  products = signal<Product[]>([]);
  all = signal<Product[]>([]); // unfiltered, for the stat cards
  error = signal('');
  search = '';
  lowStockOnly = false;

  totalUnits = computed(() => this.all().reduce((sum, p) => sum + p.stockQuantity, 0));
  stockValue = computed(() => this.all().reduce((sum, p) => sum + p.stockQuantity * p.price, 0));
  lowCount = computed(() => this.all().filter(p => p.stockQuantity < LOW_STOCK).length);

  ngOnInit() {
    this.load();
  }

  meter(qty: number) {
    return Math.max(4, Math.min(100, (qty / METER_FULL) * 100));
  }

  load() {
    const filters: string[] = [];
    const term = this.search.trim();
    if (term) {
      // escape single quotes for the OData string literal ('' is the OData escape)
      const q = term.replace(/'/g, "''");
      filters.push(`(contains(Name,'${q}') or contains(Sku,'${q.toUpperCase()}'))`);
    }
    if (this.lowStockOnly) filters.push(`StockQuantity lt ${LOW_STOCK}`);

    let params = new HttpParams().set('$orderby', 'Name');
    if (filters.length) params = params.set('$filter', filters.join(' and '));

    this.http.get<ODataResponse<Product>>('/odata/Products', { params }).subscribe({
      next: res => {
        const list = res.value.map(normalize);
        this.products.set(list);
        if (!filters.length) this.all.set(list);
        this.error.set('');
      },
      error: err => this.error.set(errorMessage(err)),
    });

    // stats should not change when the user filters, so fetch them unfiltered
    if (filters.length && this.all().length === 0) this.loadAll();
  }

  private loadAll() {
    this.http.get<ODataResponse<Product>>('/odata/Products').subscribe({
      next: res => this.all.set(res.value.map(normalize)),
    });
  }

  dialog = signal<{ kind: 'create' | 'edit' | 'restock' | 'history'; product?: Product } | null>(null);

  afterSave() {
    this.dialog.set(null);
    this.load();
    this.loadAll();
  }
}

// OData returns PascalCase property names, the REST endpoints camelCase.
function normalize(raw: any): Product {
  return {
    id: raw.Id ?? raw.id,
    sku: raw.Sku ?? raw.sku,
    name: raw.Name ?? raw.name,
    price: raw.Price ?? raw.price,
    stockQuantity: raw.StockQuantity ?? raw.stockQuantity,
  };
}
