import { Component } from '@angular/core';
import { IconComponent } from '../core/icon.component';

// Left half of the login / sign-up screens.
@Component({
  selector: 'app-auth-hero',
  imports: [IconComponent],
  host: { class: 'auth-hero' },
  template: `
    <div class="brand">
      <span class="logo"><app-icon name="layers" [size]="20" /></span>
      LagerFlow
    </div>

    <div>
      <h2>Lager og ordrer ét sted.</h2>
      <p>Følg beholdningen i realtid, håndter ordrer fra webshop og ERP, og undgå at sælge varer, du ikke har.</p>
      <ul>
        <li><app-icon name="box" [size]="16" /> Live lagerstatus med advarsel ved lav beholdning</li>
        <li><app-icon name="refresh" [size]="16" /> Automatisk import af ordrer fra ERP</li>
        <li><app-icon name="truck" [size]="16" /> Fra bestilling til afsendelse</li>
      </ul>
    </div>

    <small>Demo-projekt · .NET 10 + Angular</small>
  `,
})
export class AuthHeroComponent {}
