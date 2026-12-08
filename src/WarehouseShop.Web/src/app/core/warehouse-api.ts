import { HttpClient, HttpParams } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { ContinuationPage, MyPurchase, PurchaseReceipt, WarehouseDetail, WarehouseSummary } from './models';

/** The Warehouse API, reached through the BFF on the same origin (so no CORS and no tokens here). */
@Injectable({ providedIn: 'root' })
export class WarehouseApi {
  private readonly http = inject(HttpClient);

  list(pageSize: number, continuationToken: string | null) {
    let params = new HttpParams().set('pageSize', pageSize);
    if (continuationToken) {
      params = params.set('continuationToken', continuationToken);
    }
    return this.http.get<ContinuationPage<WarehouseSummary>>('/api/v1/warehouses', { params });
  }

  get(id: string) {
    return this.http.get<WarehouseDetail>(`/api/v1/warehouses/${encodeURIComponent(id)}`);
  }

  /** Optimistic concurrency: fails with 409 if the warehouse changed since `eTag` was read. */
  buy(id: string, eTag: string, vehicleIds: number[]) {
    return this.http.post<PurchaseReceipt>(
      `/api/v1/warehouses/${encodeURIComponent(id)}/purchases`,
      { vehicleIds },
      { headers: { 'If-Match': eTag } },
    );
  }

  myPurchases() {
    return this.http.get<MyPurchase[]>('/api/v1/purchases/me');
  }
}
