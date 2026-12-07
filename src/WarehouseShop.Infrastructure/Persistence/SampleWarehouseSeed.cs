using WarehouseShop.Domain.Entities;

namespace WarehouseShop.Infrastructure.Persistence;

public static class SampleWarehouseSeed
{
    public static IReadOnlyList<Warehouse> CreateDefault()
    {
        var addedAt = new DateTimeOffset(2026, 2, 10, 9, 0, 0, TimeSpan.Zero);

        return
        [
            new Warehouse(
                id: "wh-krk-01",
                name: "Krakow-North",
                location: new GeoLocation(50.0891, 19.9366),
                vehicleSectionLocation: "Bay A - EV & Hybrid",
                vehicles:
                [
                    new Vehicle(101, "Toyota", "Corolla Hybrid", 2024, 29500m, true, addedAt),
                    new Vehicle(102, "Mazda", "CX-5", 2023, 34200m, true, addedAt),
                    new Vehicle(103, "Volkswagen", "ID.4", 2025, 44900m, false, addedAt),
                ]),
            new Warehouse(
                id: "wh-waw-01",
                name: "Warsaw-West",
                location: new GeoLocation(52.2297, 20.9122),
                vehicleSectionLocation: "Hall B - Fleet",
                vehicles:
                [
                    new Vehicle(201, "Skoda", "Octavia", 2024, 27900m, true, addedAt),
                    new Vehicle(202, "Volvo", "XC60", 2024, 52000m, true, addedAt),
                ]),
            new Warehouse(
                id: "wh-gdn-01",
                name: "Gdansk-Port",
                location: new GeoLocation(54.3520, 18.6466),
                vehicleSectionLocation: "Pier C - Imports",
                vehicles:
                [
                    new Vehicle(301, "Hyundai", "Ioniq 5", 2025, 46800m, true, addedAt),
                    new Vehicle(302, "Kia", "Sportage", 2023, 31500m, true, addedAt),
                ]),
            new Warehouse(
                id: "wh-wro-01",
                name: "Wroclaw-South",
                location: new GeoLocation(51.1079, 17.0385),
                vehicleSectionLocation: "Lot D - City",
                vehicles:
                [
                    new Vehicle(401, "Honda", "Civic", 2024, 28900m, true, addedAt),
                    new Vehicle(402, "Subaru", "Forester", 2022, 33100m, false, addedAt),
                ]),
            new Warehouse(
                id: "wh-poz-01",
                name: "Poznan-Central",
                location: new GeoLocation(52.4064, 16.9252),
                vehicleSectionLocation: "Zone E - Executive",
                vehicles:
                [
                    new Vehicle(501, "BMW", "i4 eDrive40", 2025, 58900m, true, addedAt),
                    new Vehicle(502, "Audi", "A4 Avant", 2024, 47400m, true, addedAt),
                ]),
        ];
    }
}
