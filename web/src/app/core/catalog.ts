import { Product } from './models';

// Category codes come from LagerFlow.Domain.Products.ProductCategory. The API only
// knows the codes; Danish labels, icons and colours are a UI concern, so they live here.
export interface CategoryInfo {
  code: string;
  label: string;
  icon: string;
  hue: number; // used for the card illustrations and chips
}

export const CATEGORIES: CategoryInfo[] = [
  { code: 'keyboards', label: 'Tastaturer', icon: 'keyboard', hue: 243 },
  { code: 'mice', label: 'Mus', icon: 'mouse', hue: 199 },
  { code: 'displays', label: 'Skærme', icon: 'monitor', hue: 262 },
  { code: 'audio', label: 'Lyd', icon: 'headphones', hue: 330 },
  { code: 'docking', label: 'Docking', icon: 'dock', hue: 160 },
  { code: 'cables', label: 'Kabler', icon: 'cable', hue: 32 },
  { code: 'storage', label: 'Lagring', icon: 'drive', hue: 12 },
  { code: 'networking', label: 'Netværk', icon: 'wifi', hue: 180 },
  { code: 'other', label: 'Andet', icon: 'package', hue: 220 },
];

const BY_CODE = new Map(CATEGORIES.map(c => [c.code, c]));

export function category(code: string | null | undefined): CategoryInfo {
  return BY_CODE.get(code ?? '') ?? BY_CODE.get('other')!;
}

export type StockStatus = 'ok' | 'low' | 'out';

/** Same rule as the backend's IsBelowReorderPoint, so the UI and the dashboard agree. */
export function stockStatus(p: Pick<Product, 'stockQuantity' | 'reorderPoint'>): StockStatus {
  if (p.stockQuantity <= 0) return 'out';
  return p.stockQuantity < p.reorderPoint ? 'low' : 'ok';
}

export const STOCK_LABEL: Record<StockStatus, string> = { ok: 'På lager', low: 'Lav', out: 'Udsolgt' };

// OData returns PascalCase property names, the REST endpoints camelCase.
export function normalizeProduct(raw: any): Product {
  return {
    id: raw.Id ?? raw.id,
    sku: raw.Sku ?? raw.sku,
    name: raw.Name ?? raw.name,
    price: raw.Price ?? raw.price,
    stockQuantity: raw.StockQuantity ?? raw.stockQuantity,
    category: raw.Category ?? raw.category ?? 'other',
    description: raw.Description ?? raw.description ?? null,
    location: raw.Location ?? raw.location ?? null,
    reorderPoint: raw.ReorderPoint ?? raw.reorderPoint ?? 10,
  };
}

/** Excel-friendly CSV: semicolon separated (Danish Excel uses comma as decimal separator) with a BOM for æøå. */
export function toCsv(rows: (string | number | null)[][]): string {
  const cell = (v: string | number | null) => {
    const s = v === null ? '' : String(v);
    // guard against formula injection when the file is opened in Excel
    const safe = typeof v === 'string' && /^[=+\-@]/.test(s) ? `'${s}` : s;
    return /[;"\n]/.test(safe) ? `"${safe.replace(/"/g, '""')}"` : safe;
  };
  return '﻿' + rows.map(r => r.map(cell).join(';')).join('\r\n');
}

export function download(filename: string, content: string, type = 'text/csv;charset=utf-8') {
  const url = URL.createObjectURL(new Blob([content], { type }));
  const a = document.createElement('a');
  a.href = url;
  a.download = filename;
  a.click();
  URL.revokeObjectURL(url);
}
