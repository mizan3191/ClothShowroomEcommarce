using Microsoft.EntityFrameworkCore;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.Domain.Entities;

namespace ClothShowroom.DataAccess.Managers;

public class ImageManager : IImageManager
{
    public const long MaxImageBytes = 5 * 1024 * 1024; // 5 MB

    private static readonly Dictionary<string, string> ExtensionToMime = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
        [".gif"] = "image/gif",
        [".svg"] = "image/svg+xml"
    };

    private static readonly HashSet<string> AllowedMimes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/jpg", "image/pjpeg",
        "image/png", "image/webp", "image/gif", "image/svg+xml"
    };

    private readonly AppDbContext _db;
    public ImageManager(AppDbContext db) => _db = db;

    public Task<StoredImage?> GetAsync(int id) =>
        _db.StoredImages.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);

    public static (bool Ok, string Mime, string SafeName, string? Error) Validate(string fileName, string contentType, byte[] data)
    {
        if (data is null || data.Length == 0)
            return (false, "", "", "Image file is empty.");
        if (data.Length > MaxImageBytes)
            return (false, "", "", $"Image exceeds the {MaxImageBytes / (1024 * 1024)} MB limit.");

        var safeName = Path.GetFileName(string.IsNullOrWhiteSpace(fileName) ? "image" : fileName.Trim());
        if (safeName.Length > 260) safeName = safeName[^260..];

        var ext = Path.GetExtension(safeName);
        var mime = (contentType ?? "").Trim();

        if (string.IsNullOrWhiteSpace(mime) || !AllowedMimes.Contains(mime))
        {
            if (!ExtensionToMime.TryGetValue(ext, out var mapped))
                return (false, "", "", "Unsupported image format. Please upload JPG, PNG, WebP, GIF or SVG.");
            mime = mapped;
        }
        else if (mime.Equals("image/jpg", StringComparison.OrdinalIgnoreCase) ||
                 mime.Equals("image/pjpeg", StringComparison.OrdinalIgnoreCase))
        {
            mime = "image/jpeg";
        }

        return (true, mime, safeName, null);
    }

    public async Task<(StoredImage? Image, string? Error)> SaveAsync(string fileName, string contentType, byte[] data)
    {
        var (ok, mime, safeName, err) = Validate(fileName, contentType, data);
        if (!ok) return (null, err);

        var entity = new StoredImage
        {
            FileName = safeName,
            ContentType = mime,
            Data = data,
            Size = data.LongLength,
            CreatedAt = DateTime.UtcNow
        };
        _db.StoredImages.Add(entity);
        await _db.SaveChangesAsync();
        return (entity, null);
    }

    public async Task DeleteIfUnusedAsync(int id)
    {
        if (id <= 0) return;
        var usedByProduct = await _db.ProductImages.AnyAsync(x => x.StoredImageId == id);
        if (usedByProduct) return;
        var usedByCategory = await _db.Categories.AnyAsync(x => x.StoredImageId == id);
        if (usedByCategory) return;
        var usedByShowroom = await _db.ShowroomProfiles.AnyAsync(x => x.ShowroomImageId == id);
        if (usedByShowroom) return;

        var entity = await _db.StoredImages.FindAsync(id);
        if (entity is null) return;
        _db.StoredImages.Remove(entity);
        await _db.SaveChangesAsync();
    }
}
