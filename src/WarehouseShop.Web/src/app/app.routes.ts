import { Routes } from '@angular/router';
import { authGuard } from './core/auth.guard';

export const routes: Routes = [
  { path: '', pathMatch: 'full', redirectTo: 'warehouses' },
  {
    path: 'warehouses',
    title: 'Warehouses',
    loadComponent: () => import('./warehouses/warehouse-list').then((m) => m.WarehouseList),
  },
  {
    path: 'warehouses/:id',
    title: 'Warehouse',
    loadComponent: () => import('./warehouses/warehouse-detail').then((m) => m.WarehouseDetail),
  },
  {
    path: 'purchases',
    title: 'My purchases',
    canActivate: [authGuard],
    loadComponent: () => import('./purchases/my-purchases').then((m) => m.MyPurchases),
  },
  { path: '**', redirectTo: 'warehouses' },
];
