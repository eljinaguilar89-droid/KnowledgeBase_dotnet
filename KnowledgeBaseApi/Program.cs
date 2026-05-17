using KnowledgeBaseApi;
using KnowledgeBaseApi.Data;
using KnowledgeBaseApi.Models;

var builder = WebApplication.CreateBuilder(args);

// Allow DATABASE_URL env var to override connection string
var dbUrl = Environment.GetEnvironmentVariable("DATABASE_URL");
if (!string.IsNullOrEmpty(dbUrl))
    builder.Configuration["ConnectionStrings:DefaultConnection"] = dbUrl;

// Bind on port 3000 to match original Node app
builder.WebHost.UseUrls("http://0.0.0.0:3000");

builder.Services.AddSingleton<DbService>();
builder.Services.Configure<Microsoft.AspNetCore.Http.Json.JsonOptions>(o =>
{
    o.SerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
    o.SerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull;
});

var app = builder.Build();

// Initialise database
var db = app.Services.GetRequiredService<DbService>();
await db.EnsureTablesAsync();
await db.LogEventAsync("INFO", "System startup complete");

// ─── Serve React SPA ─────────────────────────────────────────────
app.UseDefaultFiles();   // serves wwwroot/index.html for "/"
app.UseStaticFiles();    // serves wwwroot/assets/*, etc.

// ─── Health ──────────────────────────────────────────────────────
app.MapGet("/api/health", () => Results.Ok(new { status = "ok" }));

// ─── LOGS ────────────────────────────────────────────────────────
app.MapGet("/api/logs", async (HttpContext ctx, DbService db) =>
{
    var date = ctx.Request.Query["date"].ToString();
    if (string.IsNullOrEmpty(date))
        return Results.BadRequest(new { error = "Missing date query parameter" });
    if (ctx.Request.Query["track"] == "true")
        await db.LogEventAsync("INFO", $"System logs viewed for date {date}");
    return Results.Ok(await db.GetLogsAsync(date));
});

app.MapPost("/api/logs", async (CreateLogRequest req, DbService db) =>
{
    if (string.IsNullOrEmpty(req.Level) || string.IsNullOrEmpty(req.Message) || string.IsNullOrEmpty(req.Date))
        return Results.BadRequest(new { error = "Missing required fields" });
    var log = await db.CreateLogAsync(req.Level, req.Message, req.Date);
    return Results.Created($"/api/logs/{log.Id}", log);
});

// ─── CATEGORIES ──────────────────────────────────────────────────
app.MapGet("/api/categories", async (DbService db) =>
    Results.Ok(await db.GetCategoriesAsync()));

app.MapPost("/api/categories", async (CreateCategoryRequest req, DbService db) =>
{
    var cat = new Category
    {
        Title = req.Title, FilterCategory = req.FilterCategory,
        Icon = req.Icon, Count = req.Count,
        ColorClass = req.ColorClass, Group = req.Group
    };
    return Results.Created("/api/categories", await db.CreateCategoryAsync(cat));
});

// ─── ARTICLES ────────────────────────────────────────────────────
app.MapGet("/api/articles", async (DbService db) =>
{
    var articles = await db.GetArticlesAsync();
    var mapped = articles.Select(a => MapArticleForClient(a));
    return Results.Ok(mapped);
});

app.MapPost("/api/articles", async (HttpContext ctx, DbService db) =>
{
    var body = await ctx.Request.ReadFromJsonAsync<Dictionary<string, System.Text.Json.JsonElement>>();
    if (body == null) return Results.BadRequest(new { error = "Invalid body" });
    var a = MapArticle(body);
    var created = await db.CreateArticleAsync(a);
    await db.LogEventAsync("INFO", $"Article created: {created.Title}");
    return Results.Created($"/api/articles/{created.Id}", MapArticleForClient(created));
});

app.MapPut("/api/articles/{id}", async (string id, HttpContext ctx, DbService db) =>
{
    var body = await ctx.Request.ReadFromJsonAsync<Dictionary<string, System.Text.Json.JsonElement>>();
    if (body == null) return Results.BadRequest(new { error = "Invalid body" });
    var patch = MapArticle(body);
    var updated = await db.UpdateArticleAsync(id, patch);
    if (updated == null) return Results.NotFound(new { error = "Article not found" });
    await db.LogEventAsync("INFO", $"Article updated: {updated.Title}");
    return Results.Ok(MapArticleForClient(updated));
});

app.MapDelete("/api/articles/{id}", async (string id, DbService db) =>
{
    await db.DeleteArticleAsync(id);
    return Results.Ok(new { success = true });
});

// ─── AUTH ────────────────────────────────────────────────────────
app.MapPost("/api/auth/signup", async (SignUpRequest req, DbService db) =>
{
    if (string.IsNullOrEmpty(req.Email) || string.IsNullOrEmpty(req.Password) || string.IsNullOrEmpty(req.Name))
        return Results.BadRequest(new { error = "Missing required fields" });
    if (await db.EmailExistsAsync(req.Email))
        return Results.BadRequest(new { error = "Email already exists" });
    var hashed = PasswordHasher.HashPassword(req.Password);
    var user = new User
    {
        Id = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(),
        Email = req.Email, Name = req.Name,
        Role = req.Role ?? "NEO", Password = hashed
    };
    var pub = await db.CreateUserAsync(user);
    await db.LogEventAsync("INFO", $"New user created: {req.Email}");
    return Results.Created("/api/auth/signup", pub);
});

app.MapPost("/api/auth/signin", async (SignInRequest req, DbService db) =>
{
    if (string.IsNullOrEmpty(req.Email) || string.IsNullOrEmpty(req.Password))
        return Results.BadRequest(new { error = "Missing email or password" });
    var user = await db.GetUserByEmailAsync(req.Email);
    if (user == null) return Results.Json(new { error = "Invalid credentials" },
        statusCode: StatusCodes.Status401Unauthorized);
    if (!PasswordHasher.VerifyPassword(req.Password, user.Password))
        return Results.Json(new { error = "Invalid credentials" },
            statusCode: StatusCodes.Status401Unauthorized);
    await db.LogEventAsync("INFO", $"User logged in: {user.Email}");
    return Results.Ok(new { id=user.Id, email=user.Email, name=user.Name, role=user.Role, apiKey=user.ApiKey });
});

app.MapPost("/api/auth/generate-key", async (GenerateKeyRequest req, DbService db) =>
{
    if (string.IsNullOrEmpty(req.UserId))
        return Results.BadRequest(new { error = "Missing user id" });
    var key = await db.GenerateApiKeyAsync(req.UserId);
    return Results.Ok(new { apiKey = key });
});

// ─── USERS ───────────────────────────────────────────────────────
app.MapGet("/api/users", async (DbService db) =>
    Results.Ok(await db.GetAllUsersAsync()));

app.MapPut("/api/users/{id}/role", async (string id, UpdateRoleRequest req, DbService db) =>
{
    var updated = await db.UpdateUserRoleAsync(id, req.Role);
    if (updated == null) return Results.NotFound(new { error = "User not found" });
    return Results.Ok(updated);
});

app.MapDelete("/api/users/{id}", async (string id, DbService db) =>
{
    await db.DeleteUserAsync(id);
    return Results.Ok(new { success = true });
});

// ─── PUBLIC API ──────────────────────────────────────────────────
async Task<bool> ValidateApiKey(HttpContext ctx, DbService db)
{
    if (!db.HasDatabase) return true;
    var key = ctx.Request.Headers["x-api-key"].FirstOrDefault()
           ?? ctx.Request.Query["apiKey"].ToString();
    if (string.IsNullOrEmpty(key)) return false;
    var user = await db.GetUserByApiKeyAsync(key);
    return user != null;
}

app.MapGet("/api/public/v1/articles", async (HttpContext ctx, DbService db) =>
{
    if (!await ValidateApiKey(ctx, db))
        return Results.Json(new { error = "Unauthorized: Missing or invalid API Key" },
            statusCode: StatusCodes.Status401Unauthorized);
    var articles = await db.GetPublicArticlesAsync();
    var mapped = articles.Select(a => MapArticleForClient(a));
    return Results.Ok(mapped);
});

app.MapGet("/api/public/v1/categories", async (HttpContext ctx, DbService db) =>
{
    if (!await ValidateApiKey(ctx, db))
        return Results.Json(new { error = "Unauthorized: Missing or invalid API Key" },
            statusCode: StatusCodes.Status401Unauthorized);
    return Results.Ok(await db.GetCategoriesAsync());
});

// ─── SPA Fallback ────────────────────────────────────────────────
app.MapFallback(async ctx =>
{
    if (!ctx.Request.Path.StartsWithSegments("/api"))
    {
        var wwwroot = app.Environment.WebRootPath ?? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
        var index = Path.Combine(wwwroot, "index.html");
        if (File.Exists(index))
        {
            ctx.Response.ContentType = "text/html";
            await ctx.Response.SendFileAsync(index);
            return;
        }
    }
    ctx.Response.StatusCode = 404;
});

app.Run();

// ── Helper: map JSON dict → Article ──────────────────────────────
static Article MapArticle(Dictionary<string, System.Text.Json.JsonElement> d)
{
    // Safe string extractor: handles String, Array, Object, Number, Bool, and Null kinds
    string? S(string k)
    {
        if (!d.TryGetValue(k, out var v)) return null;
        return v.ValueKind switch
        {
            System.Text.Json.JsonValueKind.Null      => null,
            System.Text.Json.JsonValueKind.Undefined => null,
            System.Text.Json.JsonValueKind.String    => v.GetString(),
            // Arrays/objects (e.g. attachments []) get serialized back to a JSON string
            _                                        => v.GetRawText()
        };
    }
    int I(string k) => d.TryGetValue(k, out var v) && v.TryGetInt32(out var n) ? n : 0;
    return new Article
    {
        Title = S("title") ?? "", Excerpt = S("excerpt") ?? "",
        Content = S("content"), Author = S("author") ?? "",
        Date = S("date") ?? "", Views = I("views"),
        Category = S("category") ?? "", CategoryColor = S("categoryColor") ?? "",
        CategoryIcon = S("categoryIcon"), Badge = S("badge"),
        Status = S("status") ?? "", AccessLevel = S("accessLevel") ?? "Public",
        AttachmentName = S("attachmentName"), AttachmentData = S("attachmentData"),
        Attachments = S("attachments")
    };
}

static object? TryParseAttachments(string? json)
{
    if (string.IsNullOrWhiteSpace(json)) return null;
    try
    {
        var trimmed = json.Trim();
        if (trimmed.StartsWith("{") || trimmed.StartsWith("["))
            return System.Text.Json.JsonSerializer.Deserialize<object>(json);
        return json;
    }
    catch
    {
        return json;
    }
}

static object MapArticleForClient(Article a)
{
    return new
    {
        id = a.Id,
        title = a.Title,
        excerpt = a.Excerpt,
        content = a.Content,
        author = a.Author,
        date = a.Date,
        views = a.Views,
        category = a.Category,
        categoryColor = a.CategoryColor,
        categoryIcon = a.CategoryIcon,
        badge = a.Badge,
        status = a.Status,
        accessLevel = a.AccessLevel,
        attachmentName = a.AttachmentName,
        attachmentData = a.AttachmentData,
        attachments = TryParseAttachments(a.Attachments),
        createdAt = a.CreatedAt
    };
}
