import { registerLocaleData } from '@angular/common';
import localeDa from '@angular/common/locales/da';
import { bootstrapApplication } from '@angular/platform-browser';
import { appConfig } from './app/app.config';
import { App } from './app/app';

// for DKK formatting (1.234,50 kr.)
registerLocaleData(localeDa);

bootstrapApplication(App, appConfig).catch(err => console.error(err));
