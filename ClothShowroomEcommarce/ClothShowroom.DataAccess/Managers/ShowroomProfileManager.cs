using System.Net.Mail;
using Microsoft.EntityFrameworkCore;
using ClothShowroom.Common;
using ClothShowroom.DataAccess.Interfaces;
using ClothShowroom.Domain.Entities;

namespace ClothShowroom.DataAccess.Managers;

/// <summary>
/// Loads and saves the single <see cref="ShowroomProfile"/> row. Uploaded images
/// go into StoredImages (served from /api/images/{id}), exactly like categories
/// and products, so the edit screen can preview them before saving.
/// </summary>
public class ShowroomProfileManager : IShowroomProfileManager
{
    private const string DefaultImageUrl = "/images/cotton-panjabi.svg";

    private readonly AppDbContext _db;
    private readonly IImageManager _images;

    public ShowroomProfileManager(AppDbContext db, IImageManager images)
    {
        _db = db;
        _images = images;
    }

    public async Task<ShowroomProfile> GetAsync()
    {
        var entity = await _db.ShowroomProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == ShowroomProfile.SingletonId);

        return entity ?? new ShowroomProfile();
    }

    public async Task<(bool Ok, string? Error)> SaveAsync(
        ShowroomProfile profile,
        ImageUploadRequest? uploadedImage = null,
        bool removeImage = false,
        string? updatedBy = null)
    {
        if (profile is null) return (false, "Nothing to save.");

        var brandMark = CleanOr(profile.BrandMark, 2, ShowroomProfile.DefaultBrandMark);
        var brandName = CleanOr(profile.BrandName, 60, ShowroomProfile.DefaultBrandName);
        var brandTagline = CleanOr(profile.BrandTagline, 80, ShowroomProfile.DefaultBrandTagline);
        var categoryEyebrow = CleanOr(profile.CategoryEyebrow, 120, ShowroomProfile.DefaultCategoryEyebrow);
        var categoryHeading = CleanOr(profile.CategoryHeading, 200, ShowroomProfile.DefaultCategoryHeading);
        var categoryDescription = CleanOr(profile.CategoryDescription, 1000, ShowroomProfile.DefaultCategoryDescription);
        var featuredEyebrow = CleanOr(profile.FeaturedEyebrow, 120, ShowroomProfile.DefaultFeaturedEyebrow);
        var featuredHeading = CleanOr(profile.FeaturedHeading, 200, ShowroomProfile.DefaultFeaturedHeading);
        var featuredDescription = CleanOr(profile.FeaturedDescription, 1000, ShowroomProfile.DefaultFeaturedDescription);
        var invoiceThanks = CleanOr(profile.InvoiceThanks, 200, ShowroomProfile.DefaultInvoiceThanks);
        var invoiceReturnNote = CleanOr(profile.InvoiceReturnNote, 300, ShowroomProfile.DefaultInvoiceReturnNote);
        var footerBlurb = Clean(profile.FooterBlurb, 400);
        var visitUsTitle = Clean(profile.VisitUsTitle, 80);
        var address = NormalizeLines(profile.Address, 400);
        var phone = Clean(profile.Phone, 80);
        var email = Clean(profile.Email, 200);
        var eyebrow = Clean(profile.ShowroomEyebrow, 120);
        var heading = Clean(profile.ShowroomHeading, 200);
        var description = Clean(profile.ShowroomDescription, 1000);

        if (string.IsNullOrWhiteSpace(heading))
            return (false, "Showroom heading is required.");
        if (!string.IsNullOrWhiteSpace(email) && !MailAddress.TryCreate(email, out _))
            return (false, "Please enter a valid email address.");

        var entity = await _db.ShowroomProfiles
            .FirstOrDefaultAsync(x => x.Id == ShowroomProfile.SingletonId);
        var isNew = entity is null;
        entity ??= new ShowroomProfile { Id = ShowroomProfile.SingletonId };

        var oldImageId = entity.ShowroomImageId;

        if (uploadedImage is not null)
        {
            var (saved, imgError) = await _images.SaveAsync(uploadedImage.FileName, uploadedImage.ContentType, uploadedImage.Data);
            if (saved is null) return (false, imgError ?? "Image could not be saved.");
            entity.ShowroomImageId = saved.Id;
            entity.ShowroomImageUrl = $"/api/images/{saved.Id}";
        }
        else if (removeImage)
        {
            entity.ShowroomImageId = null;
            entity.ShowroomImageUrl = Clean(profile.ShowroomImageUrl, 500);
        }
        else
        {
            entity.ShowroomImageUrl = Clean(profile.ShowroomImageUrl, 500);
            if (string.IsNullOrWhiteSpace(entity.ShowroomImageUrl))
                entity.ShowroomImageUrl = DefaultImageUrl;
            if (entity.ShowroomImageId is not null &&
                !entity.ShowroomImageUrl.Equals($"/api/images/{entity.ShowroomImageId}", StringComparison.OrdinalIgnoreCase))
                entity.ShowroomImageId = null;
        }

        entity.BrandMark = brandMark;
        entity.BrandName = brandName;
        entity.BrandTagline = brandTagline;
        entity.CategoryEyebrow = categoryEyebrow;
        entity.CategoryHeading = categoryHeading;
        entity.CategoryDescription = categoryDescription;
        entity.FeaturedEyebrow = featuredEyebrow;
        entity.FeaturedHeading = featuredHeading;
        entity.FeaturedDescription = featuredDescription;
        entity.InvoiceThanks = invoiceThanks;
        entity.InvoiceReturnNote = invoiceReturnNote;
        entity.FooterBlurb = footerBlurb;
        entity.VisitUsTitle = visitUsTitle;
        entity.Address = address;
        entity.Phone = phone;
        entity.Email = email;
        entity.ShowroomEyebrow = eyebrow;
        entity.ShowroomHeading = heading;
        entity.ShowroomDescription = description;
        entity.UpdatedAt = DateTime.UtcNow;
        entity.UpdatedBy = Clean(updatedBy, 120) is { Length: > 0 } who ? who : "staff";

        if (isNew) _db.ShowroomProfiles.Add(entity);
        await _db.SaveChangesAsync();

        if (oldImageId is not null && oldImageId != entity.ShowroomImageId)
            await _images.DeleteIfUnusedAsync(oldImageId.Value);

        return (true, null);
    }

    private static string Clean(string? value, int max)
    {
        var trimmed = (value ?? "").Trim();
        return trimmed.Length <= max ? trimmed : trimmed[..max];
    }

    /// <summary>Cleans user text and falls back to the shipped default when left blank.</summary>
    private static string CleanOr(string? value, int max, string fallback)
    {
        var cleaned = Clean(value, max);
        return cleaned.Length == 0 ? fallback : cleaned;
    }

    /// <summary>Keeps intentional line breaks for the footer address, normalises CRLF.</summary>
    private static string NormalizeLines(string? value, int max)
    {
        var text = (value ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Trim();
        return text.Length <= max ? text : text[..max].TrimEnd();
    }
}
