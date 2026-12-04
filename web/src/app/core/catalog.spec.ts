import { category, normalizeProduct, stockStatus, toCsv } from './catalog';

describe('catalog helpers', () => {
  it('uses the per-product reorder point, like the backend', () => {
    expect(stockStatus({ stockQuantity: 0, reorderPoint: 5 })).toBe('out');
    expect(stockStatus({ stockQuantity: 4, reorderPoint: 5 })).toBe('low');
    expect(stockStatus({ stockQuantity: 5, reorderPoint: 5 })).toBe('ok');
    // reorder point 0 = never warn, but an empty shelf is still sold out
    expect(stockStatus({ stockQuantity: 1, reorderPoint: 0 })).toBe('ok');
  });

  it('falls back to "Andet" for unknown categories', () => {
    expect(category('keyboards').label).toBe('Tastaturer');
    expect(category('something-new').code).toBe('other');
  });

  it('maps OData PascalCase to the camelCase model', () => {
    const p = normalizeProduct({ Id: '1', Sku: 'KB-01', Name: 'Tastatur', Price: 499, StockQuantity: 3, Category: 'keyboards', Location: 'A-01-1', ReorderPoint: 8 });
    expect(p).toMatchObject({ sku: 'KB-01', location: 'A-01-1', reorderPoint: 8, description: null });
  });

  it('writes CSV that Danish Excel opens safely', () => {
    const csv = toCsv([['Navn', 'Antal'], ['=HYPERLINK("x")', -3], ['Kabel; 2 m', 4]]);
    expect(csv.startsWith('﻿')).toBe(true);
    expect(csv).toContain(`"'=HYPERLINK(""x"")";-3`); // formula neutralised, numbers untouched
    expect(csv).toContain('"Kabel; 2 m";4');
  });
});
