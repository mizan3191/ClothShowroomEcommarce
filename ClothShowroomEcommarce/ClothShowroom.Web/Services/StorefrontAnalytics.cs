using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using ClothShowroom.DataAccess;
using ClothShowroom.Domain.Entities;
using ClothShowroom.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ClothShowroom.Web.Services;

/// <summary>
/// Captures storefront behaviour (visits, location, searches and cart state)
/// into the database. Registered as a singleton and creates a short-lived
/// DbContext per write so Blazor circuits never share an EF context.
/// Every call is best-effort: analytics must never break the storefront.
/// </summary>
public class StorefrontAnalytics
{
    private const string PublicIpUrl = "https://api.ipify.org?format=json";
    private const string IpGeoUrl = "http://ip-api.com/json/{0}?fields=status,country,regionName,city,lat,lon,query";
    private const string ReverseUrl = "https://api.bigdatacloud.net/data/reverse-geocode-client?latitude={0}&longitude={1}&localityLanguage=en";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(3) };
    private static readonly ConcurrentDictionary<string, ShopperLocation> GeoCache = new(StringComparer.OrdinalIgnoreCase);

    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly IHttpContextAccessor _http;

    public StorefrontAnalytics(IDbContextFactory<AppDbContext> factory, IHttpContextAccessor http)
    {
        _factory = factory;
        _http = http;
    }

    // ── Visits & location ───────────────────────────────────────────────────

    public async Task<ShopperLocation> TouchAsync(string visitorKey, double? latitude = null, double? longitude = null)
    {
        var location = await ResolveLocationAsync(latitude, longitude);
        if (!string.IsNullOrWhiteSpace(visitorKey))
            await UpsertVisitorAsync(visitorKey, location);
        return location;
    }

    public async Task<ShopperLocation> ResolveGpsAsync(string visitorKey, double latitude, double longitude)
    {
        var location = await ResolveLocationAsync(latitude, longitude);
        if (!string.IsNullOrWhiteSpace(visitorKey))
            await UpsertVisitorAsync(visitorKey, location);
        return location;
    }

    private async Task<ShopperLocation> ResolveLocationAsync(double? latitude, double? longitude)
    {
        var ip = GetClientIp();
        var location = await ResolveIpAsync(ip);

        if (latitude is not null && longitude is not null)
        {
            var rev = await ReverseGeocodeAsync(latitude.Value, longitude.Value);
            location.Latitude = latitude;
            location.Longitude = longitude;
            location.GeoSource = "gps";
            if (rev is not null)
            {
                if (!string.IsNullOrWhiteSpace(rev.City)) location.City = rev.City!;
                if (!string.IsNullOrWhiteSpace(rev.Area)) location.Area = rev.Area!;
                if (!string.IsNullOrWhiteSpace(rev.Region)) location.Region = rev.Region!;
                if (!string.IsNullOrWhiteSpace(rev.Country)) location.Country = rev.Country!;
            }
        }

        return location;
    }

    private async Task UpsertVisitorAsync(string visitorKey, ShopperLocation location)
    {
        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            var now = DateTime.UtcNow;
            var session = await db.VisitorSessions.FirstOrDefaultAsync(v => v.VisitorKey == visitorKey);

            if (session is null)
            {
                session = new VisitorSession
                {
                    VisitorKey = visitorKey,
                    FirstSeenAt = now,
                    VisitCount = 1
                };
                db.VisitorSessions.Add(session);
            }
            else
            {
                session.VisitCount += 1;
            }

            session.LastSeenAt = now;
            session.IpAddress = Pick(location.IpAddress, session.IpAddress);
            session.Country = Pick(location.Country, session.Country);
            session.Region = Pick(location.Region, session.Region);
            session.City = Pick(location.City, session.City);
            session.Area = Pick(location.Area, session.Area);
            if (location.Latitude is not null)
            {
                session.Latitude = location.Latitude;
                session.Longitude = location.Longitude;
            }
            session.GeoSource = Pick(location.GeoSource, session.GeoSource);

            var ua = _http.HttpContext?.Request.Headers.UserAgent.ToString();
            if (!string.IsNullOrWhiteSpace(ua))
                session.UserAgent = ua.Length > 300 ? ua[..300] : ua;

            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Concurrent circuit for the same visitor key — ignore, state is already stored.
        }
        catch
        {
            // Analytics must never break the storefront.
        }
    }

    // ── Search log ──────────────────────────────────────────────────────────

    public async Task LogSearchAsync(ShopperSession session, string? term, string? categorySlug, int resultCount,
        string? matchedTerm = null, bool wasFuzzy = false)
    {
        var clean = (term ?? "").Trim();
        if (clean.Length == 0) return;

        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            db.SearchLogs.Add(new SearchLog
            {
                VisitorKey = session.VisitorKey,
                Term = Truncate(clean, 200),
                NormalizedTerm = Truncate(clean.ToLowerInvariant(), 200),
                MatchedTerm = Truncate((matchedTerm ?? "").Trim(), 200),
                WasFuzzy = wasFuzzy,
                CategorySlug = Truncate((categorySlug ?? "").Trim(), 170),
                ResultCount = resultCount,
                IpAddress = session.IpAddress,
                City = session.City,
                Area = session.Area,
                Latitude = session.Latitude,
                Longitude = session.Longitude,
                CreatedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        catch
        {
            // ignore
        }
    }

    // ── Cart snapshots ──────────────────────────────────────────────────────

    public async Task SaveCartAsync(ShopperSession session, IReadOnlyList<CartLine> lines)
    {
        if (!session.Ready) return;

        // Copy immediately: the live cart list may change before the async write runs.
        var items = lines.Select(l => new CartSnapshotItem
        {
            ProductVariantId = l.ProductVariantId,
            ProductId = l.ProductId,
            ProductName = l.ProductName,
            Options = l.Options,
            ImageUrl = l.ImageUrl,
            UnitPrice = l.UnitPrice,
            Quantity = l.Quantity
        }).ToList();

        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            var now = DateTime.UtcNow;
            var snapshot = await db.CartSnapshots
                .Include(c => c.Items)
                .Where(c => c.VisitorKey == session.VisitorKey && c.Status == CartSnapshotStatus.Active)
                .OrderByDescending(c => c.UpdatedAt)
                .FirstOrDefaultAsync();

            if (items.Count == 0)
            {
                if (snapshot is not null)
                {
                    snapshot.Status = CartSnapshotStatus.Cleared;
                    snapshot.TotalQuantity = 0;
                    snapshot.TotalAmount = 0;
                    snapshot.UpdatedAt = now;
                    db.CartSnapshotItems.RemoveRange(snapshot.Items);
                    await db.SaveChangesAsync();
                }
                return;
            }

            if (snapshot is null)
            {
                snapshot = new CartSnapshot
                {
                    VisitorKey = session.VisitorKey,
                    CreatedAt = now,
                    CustomerName = "",
                    CustomerPhone = ""
                };
                db.CartSnapshots.Add(snapshot);
            }
            else
            {
                db.CartSnapshotItems.RemoveRange(snapshot.Items);
                snapshot.Items.Clear();
            }

            snapshot.City = Pick(session.City, snapshot.City);
            snapshot.Area = Pick(session.Area, snapshot.Area);
            snapshot.TotalQuantity = items.Sum(i => i.Quantity);
            snapshot.TotalAmount = items.Sum(i => i.LineTotal);
            snapshot.Status = CartSnapshotStatus.Active;
            snapshot.UpdatedAt = now;
            snapshot.Items.AddRange(items);

            await db.SaveChangesAsync();
        }
        catch
        {
            // ignore
        }
    }

    public async Task ConvertCartAsync(ShopperSession session, int orderId, string? name, string? phone, string? city, string? area)
    {
        if (!session.Ready) return;

        try
        {
            await using var db = await _factory.CreateDbContextAsync();
            var snapshot = await db.CartSnapshots
                .Where(c => c.VisitorKey == session.VisitorKey && c.Status == CartSnapshotStatus.Active)
                .OrderByDescending(c => c.UpdatedAt)
                .FirstOrDefaultAsync();

            if (snapshot is null) return;

            snapshot.Status = CartSnapshotStatus.Converted;
            snapshot.OrderId = orderId;
            snapshot.ConvertedAt = DateTime.UtcNow;
            snapshot.UpdatedAt = DateTime.UtcNow;
            snapshot.CustomerName = Truncate((name ?? "").Trim(), 200);
            snapshot.CustomerPhone = Truncate((phone ?? "").Trim(), 40);
            snapshot.City = Pick(city, snapshot.City);
            snapshot.Area = Pick(area, snapshot.Area);

            await db.SaveChangesAsync();
        }
        catch
        {
            // ignore
        }
    }

    // ── IP / geo helpers ────────────────────────────────────────────────────

    public string GetClientIp()
    {
        var ctx = _http.HttpContext;
        var forwarded = ctx?.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        var raw = forwarded?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault();
        if (string.IsNullOrWhiteSpace(raw))
            raw = ctx?.Connection.RemoteIpAddress?.ToString();
        if (string.IsNullOrWhiteSpace(raw)) return "";

        if (IPAddress.TryParse(raw, out var parsed))
        {
            if (parsed.IsIPv4MappedToIPv6) parsed = parsed.MapToIPv4();
            return parsed.ToString();
        }
        return raw;
    }

    private async Task<ShopperLocation> ResolveIpAsync(string clientIp)
    {
        var location = new ShopperLocation { IpAddress = clientIp, GeoSource = "ip" };

        string? lookupIp = null;
        if (IPAddress.TryParse(clientIp, out var parsed) && !IsPublic(parsed))
        {
            // Local development / private network: geolocate the public egress IP instead.
            lookupIp = await GetPublicIpAsync();
        }
        else if (!string.IsNullOrWhiteSpace(clientIp))
        {
            lookupIp = clientIp;
        }

        if (string.IsNullOrWhiteSpace(lookupIp)) return location;

        if (GeoCache.TryGetValue(lookupIp, out var cached))
        {
            return Clone(cached, clientIp);
        }

        try
        {
            var url = string.Format(IpGeoUrl, Uri.EscapeDataString(lookupIp));
            using var response = await Http.GetAsync(url);
            if (!response.IsSuccessStatusCode) return location;

            var json = await response.Content.ReadAsStringAsync();
            var geo = JsonSerializer.Deserialize<IpGeoResponse>(json, JsonOptions);
            if (geo is null || !string.Equals(geo.status, "success", StringComparison.OrdinalIgnoreCase))
                return location;

            var resolved = new ShopperLocation
            {
                IpAddress = clientIp,
                Country = geo.country ?? "",
                Region = geo.regionName ?? "",
                City = geo.city ?? "",
                Area = "",
                Latitude = geo.lat,
                Longitude = geo.lon,
                GeoSource = "ip"
            };
            GeoCache[lookupIp] = resolved;
            return Clone(resolved, clientIp);
        }
        catch
        {
            return location;
        }
    }

    private async Task<string?> GetPublicIpAsync()
    {
        if (GeoCache.TryGetValue("__public_ip__", out var cached) &&
            !string.IsNullOrWhiteSpace(cached.IpAddress))
        {
            return cached.IpAddress;
        }

        try
        {
            using var response = await Http.GetAsync(PublicIpUrl);
            if (!response.IsSuccessStatusCode) return null;
            var json = await response.Content.ReadAsStringAsync();
            var result = JsonSerializer.Deserialize<PublicIpResponse>(json, JsonOptions);
            if (string.IsNullOrWhiteSpace(result?.ip)) return null;

            GeoCache["__public_ip__"] = new ShopperLocation { IpAddress = result.ip };
            return result.ip;
        }
        catch
        {
            return null;
        }
    }

    private async Task<ReverseResult?> ReverseGeocodeAsync(double latitude, double longitude)
    {
        try
        {
            var url = string.Format(ReverseUrl,
                latitude.ToString(System.Globalization.CultureInfo.InvariantCulture),
                longitude.ToString(System.Globalization.CultureInfo.InvariantCulture));
            using var response = await Http.GetAsync(url);
            if (!response.IsSuccessStatusCode) return null;

            var json = await response.Content.ReadAsStringAsync();
            var rev = JsonSerializer.Deserialize<ReverseGeoResponse>(json, JsonOptions);
            if (rev is null) return null;

            var area = FirstNonEmpty(rev.locality, rev.city, rev.localityInfo?.administrative?.LastOrDefault()?.name);
            return new ReverseResult
            {
                City = FirstNonEmpty(rev.city, rev.principalSubdivision),
                Area = area ?? "",
                Region = rev.principalSubdivision ?? "",
                Country = rev.countryName ?? ""
            };
        }
        catch
        {
            return null;
        }
    }

    private static bool IsPublic(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip)) return false;
        if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast) return false;

        var b = ip.GetAddressBytes();
        if (b.Length == 4)
        {
            if (b[0] is 0 or 10 or 127) return false;
            if (b[0] == 192 && b[1] == 168) return false;
            if (b[0] == 172 && b[1] is >= 16 and <= 31) return false;
            if (b[0] == 169 && b[1] == 254) return false;
            if (b[0] == 100 && b[1] is >= 64 and <= 127) return false;
            return true;
        }

        // IPv6 unique local fc00::/7
        return (b[0] & 0xFE) != 0xFC;
    }

    private static ShopperLocation Clone(ShopperLocation source, string ip) => new()
    {
        IpAddress = ip,
        Country = source.Country,
        Region = source.Region,
        City = source.City,
        Area = source.Area,
        Latitude = source.Latitude,
        Longitude = source.Longitude,
        GeoSource = source.GeoSource
    };

    private static string Pick(string? candidate, string fallback) =>
        string.IsNullOrWhiteSpace(candidate) ? fallback : candidate.Trim();

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private sealed class IpGeoResponse
    {
        public string? status { get; set; }
        public string? country { get; set; }
        public string? regionName { get; set; }
        public string? city { get; set; }
        public double? lat { get; set; }
        public double? lon { get; set; }
        public string? query { get; set; }
    }

    private sealed class PublicIpResponse
    {
        public string? ip { get; set; }
    }

    private sealed class ReverseGeoResponse
    {
        public string? city { get; set; }
        public string? locality { get; set; }
        public string? principalSubdivision { get; set; }
        public string? countryName { get; set; }
        public ReverseAdmin? localityInfo { get; set; }
    }

    private sealed class ReverseAdmin
    {
        public List<ReverseAdminName>? administrative { get; set; }
    }

    private sealed class ReverseAdminName
    {
        public string? name { get; set; }
    }

    private sealed class ReverseResult
    {
        public string? City { get; set; }
        public string? Area { get; set; }
        public string? Region { get; set; }
        public string? Country { get; set; }
    }
}
