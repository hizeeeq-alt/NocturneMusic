using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 105 * 1024 * 1024);
builder.Services.Configure<FormOptions>(options => options.MultipartBodyLengthLimit = 105 * 1024 * 1024);
var app = builder.Build();

var storageRoot = Path.GetFullPath(Environment.GetEnvironmentVariable("NOCTURNE_STORAGE_PATH")
    ?? Path.Combine(AppContext.BaseDirectory, "data"));
var audioRoot = Path.Combine(storageRoot, "audio");
var catalogPath = Path.Combine(storageRoot, "catalog.json");
Directory.CreateDirectory(audioRoot);
var gate = new SemaphoreSlim(1, 1);
var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
var allowedExtensions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
{
    [".mp3"] = "audio/mpeg",
    [".m4a"] = "audio/mp4",
    [".aac"] = "audio/aac",
    [".ogg"] = "audio/ogg",
    [".opus"] = "audio/ogg",
    [".flac"] = "audio/flac",
    [".wav"] = "audio/wav"
};

async Task<List<MusicTrack>> ReadCatalogAsync()
{
    if (!File.Exists(catalogPath)) return [];
    await using var input = File.OpenRead(catalogPath);
    return await JsonSerializer.DeserializeAsync<List<MusicTrack>>(input, jsonOptions) ?? [];
}

async Task WriteCatalogAsync(List<MusicTrack> catalog)
{
    var temp = catalogPath + ".tmp";
    await using (var output = File.Create(temp))
        await JsonSerializer.SerializeAsync(output, catalog, jsonOptions);
    File.Move(temp, catalogPath, true);
}

bool IsAdmin(HttpContext context)
{
    var expected = Environment.GetEnvironmentVariable("NOCTURNE_ADMIN_KEY");
    var supplied = context.Request.Headers["X-Nocturne-Admin-Key"].ToString();
    return !string.IsNullOrWhiteSpace(expected)
        && !string.IsNullOrWhiteSpace(supplied)
        && CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(expected),
            System.Text.Encoding.UTF8.GetBytes(supplied));
}

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "Nocturne Music Server" }));

app.MapGet("/api/catalog", async (string? query) =>
{
    await gate.WaitAsync();
    try
    {
        var catalog = await ReadCatalogAsync();
        var filtered = catalog.Where(track => track.OfflineAllowed);
        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim();
            filtered = filtered.Where(track =>
                track.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
                || track.Artist.Contains(term, StringComparison.OrdinalIgnoreCase)
                || track.Album.Contains(term, StringComparison.OrdinalIgnoreCase));
        }
        return Results.Ok(filtered.OrderBy(track => track.Artist).ThenBy(track => track.Title));
    }
    finally { gate.Release(); }
});

app.MapGet("/api/tracks/{id}/download", async (string id) =>
{
    await gate.WaitAsync();
    try
    {
        var track = (await ReadCatalogAsync()).FirstOrDefault(item => item.Id == id && item.OfflineAllowed);
        if (track is null) return Results.NotFound(new { error = "Track is not available for offline download." });
        var path = Path.GetFullPath(Path.Combine(audioRoot, track.StoredFile));
        if (!path.StartsWith(audioRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(path))
            return Results.NotFound(new { error = "Audio file not found." });
        return Results.File(path, track.ContentType, enableRangeProcessing: true);
    }
    finally { gate.Release(); }
});

app.MapPost("/api/admin/tracks", async (HttpContext context) =>
{
    if (!IsAdmin(context)) return Results.Unauthorized();
    var form = await context.Request.ReadFormAsync();
    var file = form.Files.GetFile("file");
    var title = form["title"].ToString().Trim();
    var artist = form["artist"].ToString().Trim();
    var license = form["license"].ToString().Trim();
    var rightsHolder = form["rightsHolder"].ToString().Trim();
    var permissionReference = form["permissionReference"].ToString().Trim();
    var rightsConfirmed = string.Equals(form["rightsConfirmed"], "true", StringComparison.OrdinalIgnoreCase);

    if (file is null || file.Length == 0) return Results.BadRequest(new { error = "Audio file is required." });
    if (file.Length > 100L * 1024 * 1024) return Results.BadRequest(new { error = "Maximum audio file size is 100 MB." });
    if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(artist))
        return Results.BadRequest(new { error = "Title and artist are required." });
    if (string.IsNullOrWhiteSpace(license) || string.IsNullOrWhiteSpace(rightsHolder) || !rightsConfirmed)
        return Results.BadRequest(new { error = "A license, rights holder and explicit rights confirmation are required." });

    var extension = Path.GetExtension(file.FileName);
    if (!allowedExtensions.TryGetValue(extension, out var contentType))
        return Results.BadRequest(new { error = "Unsupported audio format." });

    var id = Guid.NewGuid().ToString("N");
    var storedFile = id + extension.ToLowerInvariant();
    var destination = Path.Combine(audioRoot, storedFile);
    await using (var output = File.Create(destination))
        await file.CopyToAsync(output);

    var track = new MusicTrack(
        id, title, artist, form["album"].ToString().Trim(),
        license, rightsHolder, permissionReference,
        storedFile, contentType, file.Length,
        DateTimeOffset.UtcNow, true);

    await gate.WaitAsync();
    try
    {
        var catalog = await ReadCatalogAsync();
        catalog.Add(track);
        await WriteCatalogAsync(catalog);
    }
    catch
    {
        if (File.Exists(destination)) File.Delete(destination);
        throw;
    }
    finally { gate.Release(); }

    return Results.Created($"/api/tracks/{id}/download", new
    {
        track.Id, track.Title, track.Artist, track.Album, track.License,
        track.RightsHolder, track.PermissionReference, track.SizeBytes, track.OfflineAllowed
    });
}).DisableAntiforgery();

app.MapDelete("/api/admin/tracks/{id}", async (HttpContext context, string id) =>
{
    if (!IsAdmin(context)) return Results.Unauthorized();
    await gate.WaitAsync();
    try
    {
        var catalog = await ReadCatalogAsync();
        var track = catalog.FirstOrDefault(item => item.Id == id);
        if (track is null) return Results.NotFound();
        catalog.Remove(track);
        await WriteCatalogAsync(catalog);
        var path = Path.Combine(audioRoot, track.StoredFile);
        if (File.Exists(path)) File.Delete(path);
        return Results.NoContent();
    }
    finally { gate.Release(); }
});

app.Run();

record MusicTrack(
    string Id,
    string Title,
    string Artist,
    string Album,
    string License,
    string RightsHolder,
    string PermissionReference,
    string StoredFile,
    string ContentType,
    long SizeBytes,
    DateTimeOffset AddedAt,
    bool OfflineAllowed);
