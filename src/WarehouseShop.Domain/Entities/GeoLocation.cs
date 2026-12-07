using WarehouseShop.Domain.Exceptions;

namespace WarehouseShop.Domain.Entities;

public readonly record struct GeoLocation
{
    public GeoLocation(double latitude, double longitude)
    {
        if (double.IsNaN(latitude) || double.IsInfinity(latitude) || latitude is < -90.0 or > 90.0)
        {
            throw new DomainValidationException($"Latitude {latitude} must be between -90 and 90 degrees.");
        }

        if (double.IsNaN(longitude) || double.IsInfinity(longitude) || longitude is < -180.0 or > 180.0)
        {
            throw new DomainValidationException($"Longitude {longitude} must be between -180 and 180 degrees.");
        }

        Latitude = latitude;
        Longitude = longitude;
    }

    public double Latitude { get; }

    public double Longitude { get; }
}
