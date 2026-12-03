import { CurrencyPipe } from '@angular/common';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AuthService } from '../core/auth.service';
import { errorMessage } from '../core/error';
import { Product } from '../core/models';

interface ODataResponse<T> {
  '@odata.count'?: number;
  value: T[];
}

const LOW_STOCK = 10;

@Component({
  selector: 'app-products',
  imports: [FormsModule, CurrencyPipe],
  template: `
    <div class="toolbar">
      <h2>Produkter <small>({{ count() }})</small></h2>
      <input placeholder="Søg på navn eller SKU" [(ngModel)]="search" (ngModelChange)="load()" />
      <label class="inline"><input type="checkbox" [(ngModel)]="lowStockOnly" (ngModelChange)="load()" /> Kun lav beholdning</label>
    </div>

    @if (error()) { <p class="error">{{ error() }}</p> }

    <table>
      <thead>
        <tr><th>SKU</th><th>Navn</th><th class="num">Pris</th><th class="num">Lager</th>@if (auth.isAdmin()) {<th></th>}</tr>
      </thead>
      <tbody>
        @for (p of products(); track p.id) {
          <tr>
            <td><code>{{ p.sku }}</code></td>
            <td>{{ p.name }}</td>
            <td class="num">{{ p.price | currency: 'DKK' : 'symbol' : '1.2-2' : 'da' }}</td>
            <td class="num" [class.low]="p.stockQuantity < lowStock">{{ p.stockQuantity }}</td>
            @if (auth.isAdmin()) {
              <td class="actions"><button class="secondary" (click)="restock(p)">+10</button></td>
            }
          </tr>
        } @empty {
          <tr><td colspan="5" class="muted">Ingen produkter fundet.</td></tr>
        }
      </tbody>
    </table>
  `,
})
export class ProductsComponent implements OnInit {
  private http = inject(HttpClient);
  protected auth = inject(AuthService);

  readonly lowStock = LOW_STOCK;
  products = signal<Product[]>([]);
  count = signal(0);
  error = signal('');
  search = '';
  lowStockOnly = false;

  ngOnInit() {
    this.load();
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

    let params = new HttpParams().set('$orderby', 'Name').set('$count', 'true');
    if (filters.length) params = params.set('$filter', filters.join(' and '));

    this.http.get<ODataResponse<Product>>('/odata/Products', { params }).subscribe({
      next: res => {
        this.products.set(res.value.map(normalize));
        this.count.set(res['@odata.count'] ?? res.value.length);
        this.error.set('');
      },
      error: err => this.error.set(errorMessage(err)),
    });
  }

  restock(p: Product) {
    this.http.post<Product>(`/api/products/${p.id}/restock`, { quantity: 10 }).subscribe({
      next: () => this.load(),
      error: err => this.error.set(errorMessage(err)),
    });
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
