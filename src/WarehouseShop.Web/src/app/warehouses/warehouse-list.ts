import { Component, inject, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { WarehouseSummary } from '../core/models';
import { problemMessage } from '../core/problem';
import { WarehouseApi } from '../core/warehouse-api';

@Component({
  selector: 'app-warehouse-list',
  imports: [RouterLink],
  template: `
    <h1>Warehouses</h1>
    @if (error(); as message) {
      <p class="alert alert-error" role="alert">{{ message }}</p>
    }
    <ul class="cards" data-testid="warehouse-list">
      @for (warehouse of warehouses(); track warehouse.id) {
        <li class="card">
          <a [routerLink]="['/warehouses', warehouse.id]" [attr.data-testid]="'warehouse-' + warehouse.id">
            <h2>{{ warehouse.name }}</h2>
          </a>
          <p class="muted">{{ warehouse.vehicleSectionLocation }}</p>
          <p>
            <strong>{{ warehouse.availableVehicles }}</strong> of {{ warehouse.totalVehicles }} vehicles
            available
          </p>
        </li>
      } @empty {
        @if (!loading()) {
          <li class="muted">No warehouses yet.</li>
        }
      }
    </ul>
    @if (continuationToken()) {
      <button type="button" (click)="loadMore()" [disabled]="loading()">Load more</button>
    }
  `,
})
export class WarehouseList implements OnInit {
  private readonly api = inject(WarehouseApi);

  protected readonly warehouses = signal<WarehouseSummary[]>([]);
  /** Cosmos DB continuation token for the next page; null when there is none. */
  protected readonly continuationToken = signal<string | null>(null);
  protected readonly loading = signal(false);
  protected readonly error = signal<string | null>(null);

  ngOnInit(): void {
    void this.loadMore();
  }

  protected async loadMore(): Promise<void> {
    this.loading.set(true);
    this.error.set(null);
    try {
      const page = await firstValueFrom(this.api.list(12, this.continuationToken()));
      this.warehouses.update((current) => [...current, ...page.items]);
      this.continuationToken.set(page.hasMore ? page.continuationToken : null);
    } catch (error) {
      this.error.set(problemMessage(error, 'Could not load warehouses.'));
    } finally {
      this.loading.set(false);
    }
  }
}
