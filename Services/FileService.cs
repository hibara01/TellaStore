using Microsoft.AspNetCore.Http;
using TellaStore.Services.Interfaces;

namespace TellaStore.Services;

public class FileService : IFileService
{
    private readonly IWebHostEnvironment _environment;
    private static readonly string[] AllowedExtensions =
    [
        ".jpg", ".jpeg", ".png", ".webp", ".gif", ".bmp", ".tif", ".tiff", ".ico"
    ];
    private const long MaxFileSize = 5 * 1024 * 1024;

    public FileService(IWebHostEnvironment environment)
    {
        _environment = environment;
    }

    private static bool IsValidImageSignature(Stream stream)
    {
        try
        {
            Span<byte> header = stackalloc byte[12];
            stream.ReadExactly(header);
            return IsJpeg(header) || IsPng(header) || IsGif(header)
                || IsBmp(header) || IsTiff(header) || IsWebp(header) || IsIco(header);
        }
        catch (EndOfStreamException)
        {
            return false;
        }
    }

    private static bool IsJpeg(Span<byte> h) => h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF;
    private static bool IsPng(Span<byte> h) => h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47;
    private static bool IsGif(Span<byte> h) => h[0] == 0x47 && h[1] == 0x49 && h[2] == 0x46;
    private static bool IsBmp(Span<byte> h) => h[0] == 0x42 && h[1] == 0x4D;
    private static bool IsTiff(Span<byte> h) =>
        (h[0] == 0x49 && h[1] == 0x49 && h[2] == 0x2A) ||
        (h[0] == 0x4D && h[1] == 0x4D && h[2] == 0x00);
    private static bool IsWebp(Span<byte> h) =>
        h[0] == 0x52 && h[1] == 0x49 && h[2] == 0x46 && h[3] == 0x46 &&
        h[8] == 0x57 && h[9] == 0x45 && h[10] == 0x42 && h[11] == 0x50;
    private static bool IsIco(Span<byte> h) =>
        h[0] == 0x00 && h[1] == 0x00 && h[2] == 0x01 && h[3] == 0x00;

    public async Task<(string Url, string PublicId)> UploadImageAsync(IFormFile file, string folder)
    {
        if (file == null || file.Length == 0)
            throw new ArgumentException("لم يتم تحديد ملف");

        if (file.Length > MaxFileSize)
            throw new ArgumentException("حجم الملف يتجاوز 5 ميجابايت");

        var extension = Path.GetExtension(file.FileName)?.ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
            throw new ArgumentException($"نوع الملف غير مدعوم. المتاح: {string.Join(", ", AllowedExtensions)}");

        await using (var validationStream = file.OpenReadStream())
        {
            if (!IsValidImageSignature(validationStream))
                throw new ArgumentException("الملف المرفوع ليس صورة صالحة");
        }

        var safeFolder = NormalizeFolder(folder);
        var relativeFolder = $"uploads/{safeFolder}/{DateTime.UtcNow:yyyy}/{DateTime.UtcNow:MM}";
        var fileName = $"{Guid.NewGuid():N}{extension}";
        var physicalFolder = Path.Combine(_environment.WebRootPath, relativeFolder.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(physicalFolder);

        var physicalPath = Path.Combine(physicalFolder, fileName);
        await using (var target = new FileStream(physicalPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            await file.CopyToAsync(target);
        }

        var relativePath = $"{relativeFolder}/{fileName}";
        return ($"/{relativePath}", relativePath);
    }

    public Task DeleteImageAsync(string publicId)
    {
        if (string.IsNullOrWhiteSpace(publicId)) return Task.CompletedTask;

        // Ignore external URLs and paths outside the local uploads folder.
        if (publicId.Contains("://", StringComparison.Ordinal)) return Task.CompletedTask;

        var relative = publicId.TrimStart('/');
        if (!relative.StartsWith("uploads/", StringComparison.OrdinalIgnoreCase)) return Task.CompletedTask;

        var webRoot = Path.GetFullPath(_environment.WebRootPath);
        var fullPath = Path.GetFullPath(Path.Combine(webRoot, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!fullPath.StartsWith(webRoot, StringComparison.OrdinalIgnoreCase)) return Task.CompletedTask;

        if (File.Exists(fullPath))
            File.Delete(fullPath);

        return Task.CompletedTask;
    }

    public async Task<List<(string Url, string PublicId)>> UploadMultipleAsync(
        List<IFormFile> files, string folder)
    {
        var results = new List<(string Url, string PublicId)>();
        foreach (var file in files)
        {
            var result = await UploadImageAsync(file, folder);
            results.Add(result);
        }
        return results;
    }

    public string[] GetAllowedImageExtensions() => AllowedExtensions;

    private static string NormalizeFolder(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return "general";

        var parts = folder
            .Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p != "." && p != "..")
            .Select(p => new string(p.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_').ToArray()))
            .Where(p => p.Length > 0);

        var safe = string.Join('/', parts);
        return string.IsNullOrWhiteSpace(safe) ? "general" : safe;
    }
}
