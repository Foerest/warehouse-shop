import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { AuthService } from '../core/auth.service';
import { bffInterceptor } from '../core/bff.interceptor';
import { WarehouseDetail as WarehouseDetailModel } from '../core/models';
import { NAVIGATE_TO } from '../core/navigation';
import { WarehouseDetail } from './warehouse-detail';

const warehouse = (eTag: string, soldIds: number[] = []): WarehouseDetailModel => ({
  id: 'wh-krk-01',
  name: 'Krakow-North',
  location: { latitude: 50, longitude: 19 },
  vehicleSectionLocation: 'Bay A',
  eTag,
  vehicles: [
    { id: 101, make: 'Toyota', model: 'Corolla', year: 2024, price: 29500, licensed: true, dateAddedUtc: '2026-01-01T00:00:00Z', isSold: soldIds.includes(101), soldAtUtc: null },
    { id: 102, make: 'Skoda', model: 'Octavia', year: 2023, price: 27000, licensed: true, dateAddedUtc: '2026-01-01T00:00:00Z', isSold: soldIds.includes(102), soldAtUtc: null },
    { id: 103, make: 'Fiat', model: 'Panda', year: 2022, price: 12000, licensed: false, dateAddedUtc: '2026-01-01T00:00:00Z', isSold: false, soldAtUtc: null },
  ],
});

describe('WarehouseDetail', () => {
  let fixture: ComponentFixture<WarehouseDetail>;
  let backend: HttpTestingController;
  let navigateTo: ReturnType<typeof vi.fn>;

  async function render(signedIn: boolean): Promise<void> {
    navigateTo = vi.fn();
    TestBed.configureTestingModule({
      imports: [WarehouseDetail],
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([bffInterceptor])),
        provideHttpClientTesting(),
        { provide: NAVIGATE_TO, useValue: navigateTo },
      ],
    });
    backend = TestBed.inject(HttpTestingController);

    const auth = TestBed.inject(AuthService);
    const load = auth.load();
    backend
      .expectOne('/bff/user')
      .flush(
        signedIn ? { subject: 's', userName: 'alice', displayName: null, email: null, logoutUrl: '/bff/logout?sid=1' } : null,
        signedIn ? {} : { status: 401, statusText: 'Unauthorized' },
      );
    await load;

    fixture = TestBed.createComponent(WarehouseDetail);
    fixture.componentRef.setInput('id', 'wh-krk-01');
    fixture.detectChanges();
    backend.expectOne('/api/v1/warehouses/wh-krk-01').flush(warehouse('"v1"'));
    await settle();
  }

  // The component awaits HTTP results; let those promises resolve, then render.
  async function settle(): Promise<void> {
    await fixture.whenStable();
    await new Promise((resolve) => setTimeout(resolve, 0));
    fixture.detectChanges();
    await fixture.whenStable();
  }

  const el = (selector: string) => fixture.nativeElement.querySelector(selector) as HTMLElement | null;
  const select = (vehicleId: number) => {
    (el(`[data-testid="vehicle-${vehicleId}"] input`) as HTMLInputElement).click();
    fixture.detectChanges();
  };

  it('offers login instead of buying when signed out', async () => {
    await render(false);

    expect(el('[data-testid="buy"]')).toBeNull();
    el('[data-testid="login-to-buy"]')!.click();

    expect(navigateTo).toHaveBeenCalledWith(expect.stringMatching(/^\/bff\/login\?returnUrl=/));
  });

  it('only lets available vehicles be selected', async () => {
    await render(true);

    const unlicensed = el('[data-testid="vehicle-103"] input') as HTMLInputElement;
    expect(unlicensed.disabled).toBe(true);
    expect(el('[data-testid="vehicle-103"]')!.textContent).toContain('Not licensed');
  });

  it('buys with If-Match set to the ETag it read', async () => {
    await render(true);
    select(101);

    el('[data-testid="buy"]')!.click();
    const purchase = backend.expectOne('/api/v1/warehouses/wh-krk-01/purchases');
    expect(purchase.request.headers.get('If-Match')).toBe('"v1"');
    expect(purchase.request.body).toEqual({ vehicleIds: [101] });
    purchase.flush({ warehouseId: 'wh-krk-01', warehouseName: 'Krakow-North', newETag: '"v2"', purchasedVehicles: [warehouse('"v2"').vehicles[0]], totalPrice: 29500 });
    await settle();
    backend.expectOne('/api/v1/warehouses/wh-krk-01').flush(warehouse('"v2"', [101]));
    await settle();

    expect(el('[data-testid="message"]')!.textContent).toContain('Bought 1 vehicle');
    expect(el('[data-testid="vehicle-101"]')!.textContent).toContain('Sold');
  });

  it('explains a concurrent change (409) and shows the current stock', async () => {
    await render(true);
    select(102);

    el('[data-testid="buy"]')!.click();
    backend
      .expectOne('/api/v1/warehouses/wh-krk-01/purchases')
      .flush({ title: 'Resource conflict.', status: 409 }, { status: 409, statusText: 'Conflict' });
    await settle();
    backend.expectOne('/api/v1/warehouses/wh-krk-01').flush(warehouse('"v3"', [102]));
    await settle();

    expect(el('[data-testid="message"]')!.textContent).toContain('changed while you were looking at it');
    expect(el('[data-testid="vehicle-102"]')!.textContent).toContain('Sold');
  });
});
