import { HttpClient } from '@angular/common/http';
import { Component, inject, input, OnInit, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { errorMessage } from '../core/error';
import { IconComponent } from '../core/icon.component';
import { Product } from '../core/models';

/** Create a new product, or edit name/price of an existing one (admin only). */
@Component({
  selector: 'app-product-form',
  imports: [FormsModule, IconComponent],
  template: `
    <div class="backdrop" (click)="closed.emit()">
      <form class="modal" (click)="$event.stopPropagation()" (ngSubmit)="save()">
        <header>
          <h3>{{ product() ? 'Rediger produkt' : 'Nyt produkt' }}</h3>
          <button type="button" class="icon-btn" (click)="closed.emit()"><app-icon name="x" /></button>
        </header>
        <div class="body">
          @if (error()) { <p class="error"><app-icon name="alert" [size]="16" /> {{ error() }}</p> }

          @if (!product()) {
            <label>
              SKU
              <input name="sku" [(ngModel)]="sku" required maxlength="32" placeholder="f.eks. KB-02" />
              <span class="hint">Bogstaver, tal og bindestreg. Kan ikke ændres bagefter.</span>
            </label>
          }
          <label>
            Navn
            <input name="name" [(ngModel)]="name" required maxlength="200" />
          </label>
          <div class="row2">
            <label>
              Pris (kr.)
              <input name="price" type="number" min="0" step="0.01" [(ngModel)]="price" required />
            </label>
            @if (!product()) {
              <label>
                Startbeholdning
                <input name="stock" type="number" min="0" step="1" [(ngModel)]="stock" required />
              </label>
            }
          </div>
        </div>
        <footer>
          <button type="button" class="ghost" (click)="closed.emit()">Annuller</button>
          <button type="submit" [disabled]="busy()">{{ product() ? 'Gem ændringer' : 'Opret produkt' }}</button>
        </footer>
      </form>
    </div>
  `,
})
export class ProductFormComponent implements OnInit {
  private http = inject(HttpClient);

  product = input<Product | null>(null);
  saved = output<void>();
  closed = output<void>();

  sku = '';
  name = '';
  price = 0;
  stock = 0;
  busy = signal(false);
  error = signal('');

  ngOnInit() {
    const p = this.product();
    if (p) {
      this.name = p.name;
      this.price = p.price;
    }
  }

  save() {
    this.busy.set(true);
    const p = this.product();
    const request = p
      ? this.http.put(`/api/products/${p.id}`, { name: this.name, price: this.price })
      : this.http.post('/api/products', { sku: this.sku, name: this.name, price: this.price, initialStock: this.stock });

    request.subscribe({
      next: () => this.saved.emit(),
      error: err => {
        this.error.set(errorMessage(err));
        this.busy.set(false);
      },
    });
  }
}

/** Add stock to a product (goods received). */
@Component({
  selector: 'app-restock',
  imports: [FormsModule, IconComponent],
  template: `
    <div class="backdrop" (click)="closed.emit()">
      <form class="modal" (click)="$event.stopPropagation()" (ngSubmit)="save()">
        <header>
          <h3>Varemodtagelse</h3>
          <button type="button" class="icon-btn" (click)="closed.emit()"><app-icon name="x" /></button>
        </header>
        <div class="body">
          @if (error()) { <p class="error"><app-icon name="alert" [size]="16" /> {{ error() }}</p> }
          <p class="muted" style="margin:0">
            <b style="color:var(--fg)">{{ product().name }}</b> · nuværende beholdning {{ product().stockQuantity }} stk.
          </p>
          <label>
            Antal modtaget
            <input name="qty" type="number" min="1" step="1" [(ngModel)]="quantity" required />
          </label>
          <div style="display:flex;gap:.4rem">
            @for (n of [5, 10, 25, 50]; track n) {
              <button type="button" class="ghost sm" (click)="quantity = n">+{{ n }}</button>
            }
          </div>
          <p class="muted" style="margin:0">Ny beholdning: <b style="color:var(--fg)">{{ product().stockQuantity + (quantity || 0) }} stk.</b></p>
        </div>
        <footer>
          <button type="button" class="ghost" (click)="closed.emit()">Annuller</button>
          <button type="submit" [disabled]="busy() || quantity < 1">Læg på lager</button>
        </footer>
      </form>
    </div>
  `,
})
export class RestockComponent {
  private http = inject(HttpClient);

  product = input.required<Product>();
  saved = output<void>();
  closed = output<void>();

  quantity = 10;
  busy = signal(false);
  error = signal('');

  save() {
    this.busy.set(true);
    this.http.post(`/api/products/${this.product().id}/restock`, { quantity: this.quantity }).subscribe({
      next: () => this.saved.emit(),
      error: err => {
        this.error.set(errorMessage(err));
        this.busy.set(false);
      },
    });
  }
}
