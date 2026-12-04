// Mirrors the DTOs in LagerFlow.Application. Kept by hand - for a bigger
// project I'd generate these from the OpenAPI spec instead.

export type Role = 'Admin' | 'Warehouse' | 'User';

// mirrors LagerFlow.Domain.Users.Permissions
export type Permission =
  | 'catalog.manage' | 'stock.manage' | 'orders.process'
  | 'dashboard.view' | 'integration.manage' | 'users.manage';

export interface AuthResponse {
  accessToken: string;
  expiresAtUtc: string;
  email: string;
  role: Role;
  permissions: Permission[];
}

/** Login answer when the account has two-factor turned on. */
export interface MfaRequired {
  mfaRequired: true;
  challengeToken: string;
}

export interface MfaSetup {
  secret: string;
  otpAuthUri: string;
  qrCodeDataUri: string;
}

export interface Me {
  id: string;
  email: string;
  role: Role;
  permissions: Permission[];
  createdAtUtc: string;
  activeSessions: number;
  mfaEnabled: boolean;
  recoveryCodesLeft: number;
}

export interface AppUser {
  id: string;
  email: string;
  role: Role;
  isDisabled: boolean;
  isLockedOut: boolean;
  createdAtUtc: string;
  lastLoginAtUtc: string | null;
  activeSessions: number;
  mfaEnabled: boolean;
}

export interface SecurityEvent {
  id: number;
  type: string;
  email: string | null;
  actor: string | null;
  ipAddress: string | null;
  details: string | null;
  createdAtUtc: string;
}

export interface Product {
  id: string;
  sku: string;
  name: string;
  price: number;
  stockQuantity: number;
  category: string;
  description: string | null;
  location: string | null; // shelf, e.g. "A-01-1"
  reorderPoint: number;
}

/** GET /api/shop/products - the customer's view, without internal stock data. */
export interface ShopProduct {
  id: string;
  sku: string;
  name: string;
  price: number;
  category: string;
  description: string | null;
  inStock: boolean;
  fewLeft: number | null; // only set when nearly sold out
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
  lines: OrderLine[];
  history?: OrderStatusChange[] | null; // only on GET /api/orders/{id}
}

export interface OrderStatusChange {
  status: OrderStatus;
  atUtc: string;
  changedBy: string | null; // null for customers; 'legacy' = order is older than the history
}

/** name/location are only filled in on GET /api/orders/{id}. */
export interface OrderLine {
  sku: string;
  unitPrice: number;
  quantity: number;
  name?: string | null;
  location?: string | null;
}

export interface PickListLine {
  location: string | null;
  sku: string;
  name: string;
  quantity: number;
  orderCount: number;
  inStock: number;
}

export interface PickList {
  generatedAtUtc: string;
  orderCount: number;
  itemCount: number;
  lines: PickListLine[];
  orderIds: string[];
}

export interface BatchResult {
  id: string;
  succeeded: boolean;
  error: string | null;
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

export interface OrderStats {
  total: number;
  pending: number;
  confirmed: number;
  shipped: number;
  cancelled: number;
}

export interface StockMovement {
  id: number;
  change: number;
  stockAfter: number;
  reason: 'Initial' | 'Restock' | 'OrderReserved' | 'OrderCancelled';
  orderId: string | null;
  createdAtUtc: string;
  createdBy: string;
}

export interface Dashboard {
  orders: OrderStats;
  revenueTotal: number;
  revenueLast7Days: number;
  last7Days: { date: string; orders: number; revenue: number }[];
  lowStock: { id: string; sku: string; name: string; stockQuantity: number; reorderPoint: number }[];
  openFailedImports: number;
}

export interface FailedImport {
  id: string;
  externalId: string;
  customerEmail: string;
  lines: { sku: string; quantity: number }[];
  reason: string;
  attempts: number;
  firstFailedAtUtc: string;
  lastAttemptAtUtc: string;
}

export interface AppNotification {
  id: number;
  kind: 'CustomerEmail' | 'StaffAlert';
  recipient: string | null;
  title: string;
  message: string;
  eventType: string;
  orderId: string | null;
  createdAtUtc: string;
}
