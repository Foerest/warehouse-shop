using WarehouseShop.Domain.Exceptions;

namespace WarehouseShop.Domain.Entities;

public sealed class Vehicle
{
    public Vehicle(
        int id,
        string make,
        string model,
        int year,
        decimal price,
        bool licensed,
        DateTimeOffset dateAddedUtc,
        bool isSold = false,
        DateTimeOffset? soldAtUtc = null,
        string? buyerId = null)
    {
        if (id <= 0)
        {
            throw new DomainValidationException("Vehicle id must be greater than zero.");
        }

        if (string.IsNullOrWhiteSpace(make))
        {
            throw new DomainValidationException("Vehicle make is required.");
        }

        if (string.IsNullOrWhiteSpace(model))
        {
            throw new DomainValidationException("Vehicle model is required.");
        }

        if (year is < 1886 or > 2100)
        {
            throw new DomainValidationException($"Vehicle year {year} is out of valid range [1886, 2100].");
        }

        if (price <= 0m)
        {
            throw new DomainValidationException("Vehicle price must be greater than zero.");
        }

        Id = id;
        Make = make.Trim();
        Model = model.Trim();
        Year = year;
        Price = price;
        Licensed = licensed;
        DateAddedUtc = dateAddedUtc;
        IsSold = isSold;
        SoldAtUtc = soldAtUtc;
        BuyerId = buyerId;
    }

    public int Id { get; }

    public string Make { get; }

    public string Model { get; }

    public int Year { get; }

    public decimal Price { get; }

    public bool Licensed { get; }

    public DateTimeOffset DateAddedUtc { get; }

    public bool IsSold { get; private set; }

    public DateTimeOffset? SoldAtUtc { get; private set; }

    /// <summary>Subject (`sub` claim) of the user who bought the vehicle; null while unsold.</summary>
    public string? BuyerId { get; private set; }

    internal void EnsureCanBePurchased()
    {
        if (!Licensed)
        {
            throw new VehicleNotLicensedException($"Vehicle {Id} ({Make} {Model}) is not licensed for sale.");
        }

        if (IsSold)
        {
            throw new VehicleAlreadySoldException($"Vehicle {Id} ({Make} {Model}) has already been sold.");
        }
    }

    internal void MarkSold(string buyerId, DateTimeOffset purchasedAtUtc)
    {
        EnsureCanBePurchased();
        IsSold = true;
        SoldAtUtc = purchasedAtUtc;
        BuyerId = buyerId;
    }
}
