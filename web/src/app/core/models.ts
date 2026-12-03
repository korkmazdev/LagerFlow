// Mirrors the DTOs in LagerFlow.Application. Kept by hand - for a bigger
// project I'd generate these from the OpenAPI spec instead.

export interface AuthResponse {
  accessToken: string;
  expiresAtUtc: string;
  role: 'Admin' | 'User';
}

export interface Product {
  id: string;
  sku: string;
  name: string;
  price: number;
  stockQuantity: number;
}

export type OrderStatus = 'Pending' | 'Confirmed' | 'Shipped' | 'Cancelled';

export interface Order {
  id: string;
  externalId: string | null;
  source: 'Api' | 'Erp';
  customerEmail: string;
  status: OrderStatus;
  createdAtUtc: string;
  total: number;
  lines: { sku: string; unitPrice: number; quantity: number }[];
}

export interface PagedResult<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
}

export interface ProblemDetails {
  title?: string;
  detail?: string;
  errors?: Record<string, string[]>;
}
