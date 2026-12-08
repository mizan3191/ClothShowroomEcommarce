namespace ClothShowroom.Web.Services;

/// <summary>
/// Per-circuit shopper identity and best known location. Filled once from the
/// browser after the first interactive render and then reused by cart, search
/// and checkout capture.
/// </summary>
public class ShopperSession
{
    public string VisitorKey { get; set; } = "";
    public string IpAddress { get; set; } = "";
    public string Country { get; set; } = "";
    public string Region { get; set; } = "";
    public string City { get; set; } = "";
    public string Area { get; set; } = "";
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string GeoSource { get; set; } = "";

    public bool Ready => !string.IsNullOrWhiteSpace(VisitorKey);
    public bool HasCoordinates => Latitude is not null && Longitude is not null;

    public ShopperLocation Snapshot() => new()
    {
        IpAddress = IpAddress,
        Country = Country,
        Region = Region,
        City = City,
        Area = Area,
        Latitude = Latitude,
        Longitude = Longitude,
        GeoSource = GeoSource
    };

    public void Apply(ShopperLocation location)
    {
        IpAddress = location.IpAddress;
        Country = location.Country;
        Region = location.Region;
        City = location.City;
        Area = location.Area;
        Latitude = location.Latitude;
        Longitude = location.Longitude;
        GeoSource = location.GeoSource;
    }
}

/// <summary>Location result returned by <see cref="StorefrontAnalytics"/>.</summary>
public class ShopperLocation
{
    public string IpAddress { get; set; } = "";
    public string Country { get; set; } = "";
    public string Region { get; set; } = "";
    public string City { get; set; } = "";
    public string Area { get; set; } = "";
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string GeoSource { get; set; } = "";

    public string Label => string.IsNullOrWhiteSpace(City) ? "Location not detected"
        : string.IsNullOrWhiteSpace(Area) || string.Equals(Area, City, StringComparison.OrdinalIgnoreCase)
            ? $"{City}, {Region}".Trim(',', ' ')
            : $"{Area}, {City}";
}

/// <summary>Coordinates returned by the browser geolocation API.</summary>
public class BrowserGeo
{
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double Accuracy { get; set; }
}
