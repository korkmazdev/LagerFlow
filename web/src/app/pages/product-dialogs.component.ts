import { HttpClient } from '@angular/common/http';
import { Component, inject, input, OnInit, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { CATEGORIES } from '../core/catalog';
import { errorMessage } from '../core/error';
import { IconComponent } from '../core/icon.component';
import { Product } from '../core/models';

/** Create a new product, or edit an existing one (admin only). The SKU and stock are not editable here. */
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
          <label>
            Kategori
            <select name="category" [(ngModel)]="category">
              @for (c of categories; track c.code) { <option [value]="c.code">{{ c.label }}</option> }
            </select>
          </label>
          <div class="row2">
            <label>
              Placering
              <input name="location" [(ngModel)]="location" maxlength="10" placeholder="A-01-1"
                     pattern="[A-Za-z]-\\d{2}-\\d" />
              <span class="hint">Gang-reol-hylde. Tom = ingen fast plads.</span>
            </label>
            <label>
              Genbestillingspunkt
              <input name="reorderPoint" type="number" min="0" step="1" [(ngModel)]="reorderPoint" required />
              <span class="hint">Advar når beholdningen kommer under.</span>
            </label>
          </div>
          <label>
            Beskrivelse
            <textarea name="description" rows="3" maxlength="1000" [(ngModel)]="description"></textarea>
          </label>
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
  category = 'other';
  location = '';
  reorderPoint = 10;
  description = '';
  readonly categories = CATEGORIES;
  busy = signal(false);
  error = signal('');

  ngOnInit() {
    const p = this.product();
    if (p) {
      this.name = p.name;
      this.price = p.price;
      this.category = p.category;
      this.location = p.location ?? '';
      this.reorderPoint = p.reorderPoint;
      this.description = p.description ?? '';
    }
  }

  save() {
    this.busy.set(true);
    const p = this.product();
    // location: an empty string means "clear it" on the API, so send it as typed
    const details = {
      name: this.name,
      price: this.price,
      category: this.category,
      location: this.location.trim(),
      reorderPoint: this.reorderPoint,
      description: this.description.trim(),
    };
    const request = p
      ? this.http.put(`/api/products/${p.id}`, details)
      : this.http.post('/api/products', { ...details, sku: this.sku, initialStock: this.stock, location: details.location || null });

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
