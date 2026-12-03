import { DatePipe } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import { Component, inject, OnInit, signal } from '@angular/core';
import { errorMessage } from '../core/error';
import { IconComponent } from '../core/icon.component';
import { FailedImport } from '../core/models';

interface RetryResult {
  imported: boolean;
  reason: string | null;
}

@Component({
  selector: 'app-integration',
  imports: [DatePipe, IconComponent],
  template: `
    <div class="page-head">
      <div>
        <h1>Integration</h1>
        <p>ERP-ordrer, der ikke kunne importeres automatisk.</p>
      </div>
      <div class="tools">
        <button class="ghost" (click)="load()"><app-icon name="refresh" [size]="16" /> Opdater</button>
      </div>
    </div>

    <div class="info-box">
      <app-icon name="plug" />
      <div>
        Ordrer fra ERP importeres automatisk. Hvis en ordre bryder en regel – f.eks. udsolgt vare eller ukendt SKU –
        lægges den her i stedet for at blokere køen. Fyld lageret op og prøv igen, eller afvis ordren.
      </div>
    </div>

    @if (error()) { <p class="error"><app-icon name="alert" [size]="16" /> {{ error() }}</p> }
    @if (notice()) { <p class="success-msg"><app-icon name="check" [size]="16" /> {{ notice() }}</p> }

    <div class="card">
      <table>
        <thead>
          <tr><th>ERP-ordre</th><th>Kunde</th><th>Varer</th><th>Årsag</th><th class="num">Forsøg</th><th></th></tr>
        </thead>
        <tbody>
          @for (f of failures(); track f.id) {
            <tr>
              <td>
                <div class="cell-main">{{ f.externalId }}</div>
                <div class="cell-sub">Sidst forsøgt {{ f.lastAttemptAtUtc | date: 'd. MMM, HH:mm' : undefined : 'da' }}</div>
              </td>
              <td>{{ f.customerEmail }}</td>
              <td>
                @for (l of f.lines; track l.sku) { <div><span class="muted">{{ l.quantity }}×</span> <span class="sku">{{ l.sku }}</span></div> }
              </td>
              <td class="reason">{{ f.reason }}</td>
              <td class="num">{{ f.attempts }}</td>
              <td class="actions">
                <button class="sm" [disabled]="busy() === f.id" (click)="retry(f)"><app-icon name="refresh" [size]="14" /> Prøv igen</button>
                <button class="sm danger" [disabled]="busy() === f.id" (click)="dismiss(f)">Afvis</button>
              </td>
            </tr>
          } @empty {
            <tr><td colspan="6" class="empty">Ingen fejlede importer. Alt kører som det skal ✓</td></tr>
          }
        </tbody>
      </table>
    </div>
  `,
})
export class IntegrationComponent implements OnInit {
  private http = inject(HttpClient);

  failures = signal<FailedImport[]>([]);
  busy = signal<string | null>(null);
  error = signal('');
  notice = signal('');

  ngOnInit() {
    this.load();
  }

  load() {
    this.http.get<FailedImport[]>('/api/integration/failed-imports').subscribe({
      next: list => this.failures.set(list),
      error: err => this.error.set(errorMessage(err)),
    });
  }

  retry(f: FailedImport) {
    this.busy.set(f.id);
    this.error.set('');
    this.notice.set('');
    this.http.post<RetryResult>(`/api/integration/failed-imports/${f.id}/retry`, null).subscribe({
      next: res => {
        this.busy.set(null);
        if (res.imported) this.notice.set(`${f.externalId} er importeret.`);
        else this.error.set(`${f.externalId}: ${res.reason}`);
        this.load();
      },
      error: err => {
        this.busy.set(null);
        this.error.set(errorMessage(err));
      },
    });
  }

  dismiss(f: FailedImport) {
    if (!confirm(`Afvis ${f.externalId}? Ordren importeres ikke.`)) return;
    this.busy.set(f.id);
    this.http.post(`/api/integration/failed-imports/${f.id}/dismiss`, null).subscribe({
      next: () => {
        this.busy.set(null);
        this.failures.update(list => list.filter(x => x.id !== f.id));
      },
      error: err => {
        this.busy.set(null);
        this.error.set(errorMessage(err));
      },
    });
  }
}
