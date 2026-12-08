// Shapes of the JSON returned by the BFF (/bff/*) and, through it, the Warehouse API (/api/*).

export interface BffUser {
  subject: string;
  userName: string;
  displayName: string | null;
  email: string | null;
  /** Includes the session id: logout only works from this app, not from a cross-site link. */
  logoutUrl: string;
}

export interface GeoLocation {
  latitude: number;
  longitude: number;
}

export interface Vehicle {
  id: number;
  make: string;
  model: string;
  year: number;
  price: number;
  licensed: boolean;
  dateAddedUtc: string;
  isSold: boolean;
  soldAtUtc: string | null;
}

export interface WarehouseSummary {
  id: string;
  name: string;
  location: GeoLocation;
  vehicleSectionLocation: string;
  totalVehicles: number;
  availableVehicles: number;
}

export interface WarehouseDetail {
  id: string;
  name: string;
  location: GeoLocation;
  vehicleSectionLocation: string;
  /** Version of the warehouse document; sent back as If-Match when buying. */
  eTag: string;
  vehicles: Vehicle[];
}

export interface ContinuationPage<T> {
  items: T[];
  continuationToken: string | null;
  hasMore: boolean;
}

export interface PurchaseReceipt {
  warehouseId: string;
  warehouseName: string;
  newETag: string;
  purchasedVehicles: Vehicle[];
  totalPrice: number;
}

export interface MyPurchase {
  warehouseId: string;
  warehouseName: string;
  vehicle: Vehicle;
}

export interface ProblemDetails {
  title?: string;
  detail?: string;
  status?: number;
}
