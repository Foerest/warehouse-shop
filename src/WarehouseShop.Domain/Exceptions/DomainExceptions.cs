namespace WarehouseShop.Domain.Exceptions;

public class DomainValidationException : Exception
{
    public DomainValidationException()
    {
    }

    public DomainValidationException(string message)
        : base(message)
    {
    }

    public DomainValidationException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public class WarehouseNotFoundException : Exception
{
    public WarehouseNotFoundException()
    {
    }

    public WarehouseNotFoundException(string message)
        : base(message)
    {
    }

    public WarehouseNotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public class VehicleNotFoundException : Exception
{
    public VehicleNotFoundException()
    {
    }

    public VehicleNotFoundException(string message)
        : base(message)
    {
    }

    public VehicleNotFoundException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public class VehicleNotLicensedException : Exception
{
    public VehicleNotLicensedException()
    {
    }

    public VehicleNotLicensedException(string message)
        : base(message)
    {
    }

    public VehicleNotLicensedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public class VehicleAlreadySoldException : Exception
{
    public VehicleAlreadySoldException()
    {
    }

    public VehicleAlreadySoldException(string message)
        : base(message)
    {
    }

    public VehicleAlreadySoldException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public class ConcurrencyConflictException : Exception
{
    public ConcurrencyConflictException()
    {
    }

    public ConcurrencyConflictException(string message)
        : base(message)
    {
    }

    public ConcurrencyConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
