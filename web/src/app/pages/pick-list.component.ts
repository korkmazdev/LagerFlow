import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, inject, OnInit, output, signal } from '@angular/core';
import { errorMessage } from '../core/error';
import { IconComponent } from '../core/icon.component';
import { PickList } from '../core/models';

/**
 * Everything that has to be picked for the confirmed orders, summed per product and
 * sorted by shelf, so the picker walks the warehouse once instead of once per order.
 * Printable: the print stylesheet hides the rest of the app.
 */
@Component({
  selector: 'app-pick-list',
  imports: [DatePipe, IconComponent],
  template: `
    <div class="backdrop" (click)="closed.emit()">
      <div class="modal wide print-area" (click)="$event.stopPropagation()">
        <header>
          <div>
            <h3><app-icon name="clipboard" [size]="18" /> Plukliste</h3>
            @if (list(); as l) {
              <span class="muted small">
                {{ l.orderCount }} bekræftede ordrer · {{ l.itemCount }} stk. · {{ l.generatedAtUtc | date: 'd. MMM yyyy HH:mm' : undefined : 'da' }}
              </span>
            }
          </div>
          <button type="button" class="icon-btn no-print" (click)="closed.emit()"><app-icon name="x" /></button>
        </header>
        <div class="body">
          @if (error()) { <p class="error">{{ error() }}</p> }
          @if (list(); as l) {
            @if (l.lines.length) {
              <table class="pick">
                <thead>
                  <tr><th class="tick"></th><th>Placering</th><th>Vare</th><th class="num">Antal</th><th class="num">Ordrer</th><th class="num">På hylde</th></tr>
                </thead>
                <tbody>
                  @for (line of l.lines; track line.sku) {
                    <tr>
                      <td class="tick"><span class="box"></span></td>
                      <td><b class="loc big">{{ line.location ?? 'Ingen plads' }}</b></td>
                      <td><div class="cell-main">{{ line.name }}</div><span class="sku">{{ line.sku }}</span></td>
                      <td class="num"><b class="pick-qty">{{ line.quantity }}</b></td>
                      <td class="num">{{ line.orderCount }}</td>
                      <td class="num muted">{{ line.inStock }}</td>
                    </tr>
                  }
                </tbody>
              </table>
              <p class="muted small" style="margin:.75rem 0 0">
                "På hylde" er beholdningen efter reservation. Varerne er allerede trukket fra, da ordrerne blev afgivet.
              </p>
            } @else {
              <div class="empty">
                <app-icon name="check" [size]="28" /><br />
                Intet at plukke. Bekræft afventende ordrer for at få dem på listen.
              </div>
            }
          }
        </div>
        <footer class="no-print">
          <button type="button" class="ghost" (click)="closed.emit()">Luk</button>
          <button type="button" [disabled]="!list()?.lines?.length" (click)="print()"><app-icon name="printer" [size]="16" /> Udskriv</button>
        </footer>
      </div>
    </div>
  `,
})
export class PickListComponent implements OnInit {
  private http = inject(HttpClient);
  closed = output<void>();

  list = signal<PickList | null>(null);
  error = signal('');

  ngOnInit() {
    this.http.get<PickList>('/api/orders/pick-list').subscribe({
      next: l => this.list.set(l),
      error: err => this.error.set(errorMessage(err)),
    });
  }

  print() {
    window.print();
  }
}
