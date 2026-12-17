using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ShopRag.Api.Controllers;

[ApiController]
[Authorize(Policy = "AdminOnly")]
[Route("api/admin/product-images")]
public sealed class ProductImageUploadController(IWebHostEnvironment environment) : ControllerBase
{
    private const long MaxFileSize = 8 * 1024 * 1024;
    private const long MaxRequestSize = MaxFileSize + 64 * 1024;

    [HttpPost]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxRequestSize)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestSize)]
    public async Task<ActionResult<ProductImageUploadResponse>> Upload(IFormFile file, CancellationToken cancellationToken)
    {
        if (file.Length is <= 0 or > MaxFileSize)
            return BadRequest(new ProblemDetails { Title = "Виберіть непорожнє зображення розміром до 8 МіБ." });

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        await using var input = file.OpenReadStream();
        var header = new byte[12];
        var headerLength = await input.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
        if (headerLength < header.Length || !MatchesFormat(header, extension))
            return BadRequest(new ProblemDetails { Title = "Виберіть файл у форматі JPG, PNG або WebP." });

        var directory = Path.Combine(environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot"), "uploads", "products");
        Directory.CreateDirectory(directory);
        var filename = $"{Guid.NewGuid():N}{extension}";
        var staged = Path.Combine(directory, $"{filename}.tmp");
        try
        {
            await using (var output = System.IO.File.Create(staged))
            {
                await output.WriteAsync(header, cancellationToken);
                await input.CopyToAsync(output, cancellationToken);
            }
            System.IO.File.Move(staged, Path.Combine(directory, filename));
        }
        finally
        {
            System.IO.File.Delete(staged);
        }
        return Ok(new ProductImageUploadResponse($"/uploads/products/{filename}"));
    }

    private static bool MatchesFormat(ReadOnlySpan<byte> header, string extension) => extension switch
    {
        ".jpg" or ".jpeg" => header.StartsWith(new byte[] { 0xff, 0xd8, 0xff }),
        ".png" => header.StartsWith(new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a }),
        ".webp" => header[..4].SequenceEqual("RIFF"u8) && header[8..].SequenceEqual("WEBP"u8),
        _ => false
    };
}

public sealed record ProductImageUploadResponse(string ImageUrl);
