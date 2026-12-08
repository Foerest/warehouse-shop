import { DecimalPipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { Component, computed, inject, input, OnInit, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { AuthService } from '../core/auth.service';
import { Vehicle, WarehouseDetail as WarehouseDetailModel } from '../core/models';
import { problemMessage } from '../core/problem';
import { WarehouseApi } from '../core/warehouse-api';

type Message = { kind: 'success' | 'info' | 'error'; text: string };

@Component({
  selector: 'app-warehouse-detail',
  imports: [DecimalPipe, RouterLink],
  template: `
    <p><a routerLink="/warehouses">&larr; All warehouses</a></p>
    @if (warehouse(); as w) {
      <h1>{{ w.name }}</h1>
      <p class="muted">{{ w.vehicleSectionLocation }}</p>

      @if (message(); as m) {
        <p [class]="'alert alert-' + m.kind" role="status" data-testid="message">
          {{ m.text }}
        </p>
      }

      <table>
        <thead>
          <tr>
            <th scope="col"><span class="visually-hidden">Select</span></th>
            <th scope="col">Vehicle</th>
            <th scope="col">Year</th>
            <th scope="col" class="num">Price</th>
            <th scope="col">Status</th>
          </tr>
        </thead>
        <tbody>
          @for (vehicle of w.vehicles; track vehicle.id) {
            <tr [attr.data-testid]="'vehicle-' + vehicle.id">
              <td>
                <input
                  type="checkbox"
                  [attr.aria-label]="'Select ' + vehicle.make + ' ' + vehicle.model"
                  [disabled]="!isAvailable(vehicle) || busy()"
                  [checked]="selected().has(vehicle.id)"
                  (change)="toggle(vehicle.id)"
                />
              </td>
              <td>{{ vehicle.make }} {{ vehicle.model }}</td>
              <td>{{ vehicle.year }}</td>
              <td class="num">{{ vehicle.price | number: '1.0-0' }}</td>
              <td>
                @if (vehicle.isSold) {
                  <span class="badge badge-sold">Sold</span>
                } @else if (!vehicle.licensed) {
                  <span class="badge badge-muted">Not licensed</span>
                } @else {
                  <span class="badge badge-ok">Available</span>
                }
              </td>
            </tr>
          }
        </tbody>
      </table>

      <div class="actions">
        @if (auth.isSignedIn()) {
          <button type="button" (click)="buy()" [disabled]="selected().size === 0 || busy()" data-testid="buy">
            Buy selected ({{ selected().size }})@if (selected().size) { &middot; {{ total() | number: '1.0-0' }} }
          </button>
        } @else {
          <button type="button" (click)="auth.login(router.url)" data-testid="login-to-buy">Log in to buy</button>
        }
      </div>
    } @else if (error(); as e) {
      <p class="alert alert-error" role="alert">{{ e }}</p>
    } @else {
      <p class="muted">Loading&hellip;</p>
    }
  `,
})
export class WarehouseDetail implements OnInit {
  private readonly api = inject(WarehouseApi);
  protected readonly auth = inject(AuthService);
  protected readonly router = inject(Router);

  /** Route parameter (component input binding). */
  readonly id = input.required<string>();

  protected readonly warehouse = signal<WarehouseDetailModel | null>(null);
  protected readonly selected = signal<ReadonlySet<number>>(new Set());
  protected readonly busy = signal(false);
  protected readonly message = signal<Message | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly total = computed(() =>
    (this.warehouse()?.vehicles ?? []).filter((v) => this.selected().has(v.id)).reduce((sum, v) => sum + v.price, 0),
  );

  ngOnInit(): void {
    void this.reload();
  }

  protected isAvailable(vehicle: Vehicle): boolean {
    return vehicle.licensed && !vehicle.isSold;
  }

  protected toggle(vehicleId: number): void {
    this.selected.update((current) => {
      const next = new Set(current);
      if (!next.delete(vehicleId)) {
        next.add(vehicleId);
      }
      return next;
    });
  }

  protected async buy(): Promise<void> {
    const warehouse = this.warehouse();
    if (!warehouse || this.selected().size === 0) {
      return;
    }

    this.busy.set(true);
    try {
      const receipt = await firstValueFrom(this.api.buy(warehouse.id, warehouse.eTag, [...this.selected()]));
      const count = receipt.purchasedVehicles.length;
      this.message.set({
        kind: 'success',
        text: `Bought ${count} vehicle${count === 1 ? '' : 's'} for ${receipt.totalPrice.toLocaleString()}.`,
      });
      await this.reload();
    } catch (error) {
      this.message.set(this.describePurchaseError(error));
      if (error instanceof HttpErrorResponse && error.status === 409) {
        // Someone else changed the warehouse: show the current stock instead of retrying blindly.
        await this.reload();
      }
    } finally {
      this.busy.set(false);
    }
  }

  private describePurchaseError(error: unknown): Message {
    if (error instanceof HttpErrorResponse) {
      switch (error.status) {
        case 409:
          return {
            kind: 'info',
            text: 'This warehouse changed while you were looking at it (someone else bought a vehicle). ' +
              'The list is up to date now, please check your selection.',
          };
        case 401:
          return { kind: 'error', text: 'Your session has ended. Please log in again.' };
      }
    }
    return { kind: 'error', text: problemMessage(error, 'The purchase failed. Please try again.') };
  }

  private async reload(): Promise<void> {
    try {
      this.warehouse.set(await firstValueFrom(this.api.get(this.id())));
      this.selected.set(new Set());
      this.error.set(null);
    } catch (error) {
      this.error.set(problemMessage(error, 'Could not load this warehouse.'));
    }
  }
}
