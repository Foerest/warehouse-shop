import { DatePipe, DecimalPipe } from '@angular/common';
import { Component, inject, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { MyPurchase } from '../core/models';
import { problemMessage } from '../core/problem';
import { WarehouseApi } from '../core/warehouse-api';

@Component({
  selector: 'app-my-purchases',
  imports: [DatePipe, DecimalPipe, RouterLink],
  template: `
    <h1>My purchases</h1>
    @if (error(); as message) {
      <p class="alert alert-error" role="alert">{{ message }}</p>
    }
    @if (purchases(); as list) {
      @if (list.length === 0) {
        <p class="muted">No purchases yet. <a routerLink="/warehouses">Browse warehouses</a>.</p>
      } @else {
        <table data-testid="purchases">
          <thead>
            <tr>
              <th scope="col">Vehicle</th>
              <th scope="col">Warehouse</th>
              <th scope="col" class="num">Price</th>
              <th scope="col">Bought</th>
            </tr>
          </thead>
          <tbody>
            @for (purchase of list; track purchase.warehouseId + '/' + purchase.vehicle.id) {
              <tr>
                <td>{{ purchase.vehicle.make }} {{ purchase.vehicle.model }} ({{ purchase.vehicle.year }})</td>
                <td><a [routerLink]="['/warehouses', purchase.warehouseId]">{{ purchase.warehouseName }}</a></td>
                <td class="num">{{ purchase.vehicle.price | number: '1.0-0' }}</td>
                <td>{{ purchase.vehicle.soldAtUtc | date: 'medium' }}</td>
              </tr>
            }
          </tbody>
        </table>
      }
    }
  `,
})
export class MyPurchases implements OnInit {
  private readonly api = inject(WarehouseApi);

  protected readonly purchases = signal<MyPurchase[] | null>(null);
  protected readonly error = signal<string | null>(null);

  async ngOnInit(): Promise<void> {
    try {
      this.purchases.set(await firstValueFrom(this.api.myPurchases()));
    } catch (error) {
      this.error.set(problemMessage(error, 'Could not load your purchases.'));
    }
  }
}
