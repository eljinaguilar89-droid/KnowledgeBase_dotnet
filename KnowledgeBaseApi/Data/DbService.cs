using System.Data;
using System.Data.Common;
using System.Text.Json;
using KnowledgeBaseApi.Models;
using KnowledgeBaseApi.Services;

namespace KnowledgeBaseApi.Data;

/// <summary>
/// Data access layer. Uses in-memory stores when DATABASE_URL is not set.
/// When DATABASE_URL is set, uses Npgsql (add the Npgsql 8.x NuGet package).
/// </summary>
public class DbService
{
    private readonly string? _connectionString;
    public bool HasDatabase => !string.IsNullOrEmpty(_connectionString);
    private readonly S3Storage? _s3Storage;
    public bool HasS3 => _s3Storage != null;

    // In-memory stores (used when no DATABASE_URL)
    private readonly List<Article> _articles = new(MockData.Articles.Select(a => a.Clone()));
    private readonly List<Category> _categories = new(MockData.Categories.Select(c => c.Clone()));
    private readonly List<SystemLog> _logs = new()
    {
        new() { Id="1", Level="INFO", Message="System startup complete",
                Date=DateTime.UtcNow.ToString("yyyy-MM-dd"), CreatedAt=DateTime.UtcNow }
    };
    private readonly List<User> _users = new();

    public DbService(IConfiguration config)
    {
        _connectionString = config.GetConnectionString("DefaultConnection");
        if (string.IsNullOrEmpty(_connectionString))
            _connectionString = Environment.GetEnvironmentVariable("DATABASE_URL");
        if (string.IsNullOrWhiteSpace(_connectionString))
            _connectionString = null;

        // Optional AWS S3 configuration for attachments
        var s3Bucket = config["Aws:S3Bucket"] ?? Environment.GetEnvironmentVariable("AWS_S3_BUCKET");
        if (!string.IsNullOrEmpty(s3Bucket))
        {
            var s3Region = config["Aws:S3Region"] ?? Environment.GetEnvironmentVariable("AWS_S3_REGION");
            var s3Prefix = config["Aws:S3Prefix"] ?? Environment.GetEnvironmentVariable("AWS_S3_PREFIX");
            var awsKey = Environment.GetEnvironmentVariable("AWS_ACCESS_KEY_ID");
            var awsSecret = Environment.GetEnvironmentVariable("AWS_SECRET_ACCESS_KEY");
            _s3Storage = new S3Storage(s3Bucket, s3Region, s3Prefix, awsKey, awsSecret);
        }
    }

    private DbConnection GetConn()
    {
        // Load Npgsql dynamically so the project compiles without the NuGet package.
        // When Npgsql is installed, it will be found automatically.
        var connType = Type.GetType("Npgsql.NpgsqlConnection, Npgsql")
            ?? throw new InvalidOperationException(
                "Npgsql assembly not found. Add the 'Npgsql' NuGet package to use PostgreSQL.");
        var conn = (DbConnection)Activator.CreateInstance(connType, _connectionString)!;
        return conn;
    }

    public async Task EnsureTablesAsync()
    {
        if (!HasDatabase) return;
        using var conn = GetConn();
        await conn.OpenAsync();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            CREATE TABLE IF NOT EXISTS users (
                id TEXT PRIMARY KEY,
                email TEXT NOT NULL UNIQUE,
                password TEXT NOT NULL,
                name TEXT NOT NULL,
                role TEXT NOT NULL DEFAULT 'NEO',
                api_key TEXT,
                created_at TIMESTAMPTZ DEFAULT NOW()
            );
            CREATE TABLE IF NOT EXISTS categories (
                id TEXT PRIMARY KEY,
                title TEXT NOT NULL,
                filter_category TEXT NOT NULL,
                icon TEXT NOT NULL,
                count TEXT,
                color_class TEXT NOT NULL,
                grp TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS system_logs (
                id TEXT PRIMARY KEY,
                level TEXT NOT NULL,
                message TEXT NOT NULL,
                date TEXT NOT NULL,
                created_at TIMESTAMPTZ DEFAULT NOW()
            );
            CREATE TABLE IF NOT EXISTS articles (
                id TEXT PRIMARY KEY,
                title TEXT NOT NULL,
                excerpt TEXT NOT NULL,
                content TEXT,
                author TEXT NOT NULL,
                date TEXT NOT NULL,
                views INTEGER DEFAULT 0,
                category TEXT NOT NULL,
                category_color TEXT NOT NULL,
                category_icon TEXT,
                badge TEXT,
                status TEXT NOT NULL,
                access_level TEXT NOT NULL DEFAULT 'Public',
                attachment_name TEXT,
                attachment_data TEXT,
                attachments TEXT,
                created_at TIMESTAMPTZ DEFAULT NOW()
            );";
        await cmd.ExecuteNonQueryAsync();
    }

    // Helper: add a parameter to any DbCommand
    private static void AddParam(DbCommand cmd, string name, object? value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value ?? DBNull.Value;
        cmd.Parameters.Add(p);
    }

    // ─── LOGS ─────────────────────────────────────────────────────────
    public async Task LogEventAsync(string level, string message)
    {
        var date = DateTime.UtcNow.ToString("yyyy-MM-dd");
        try
        {
            if (!HasDatabase)
            {
                lock (_logs)
                    _logs.Insert(0, new() { Id=Ts(), Level=level, Message=message, Date=date, CreatedAt=DateTime.UtcNow });
                return;
            }
            using var conn = GetConn(); await conn.OpenAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO system_logs (id,level,message,date) VALUES (@Id,@Level,@Message,@Date)";
            AddParam(cmd,"@Id",Ts()); AddParam(cmd,"@Level",level);
            AddParam(cmd,"@Message",message); AddParam(cmd,"@Date",date);
            await cmd.ExecuteNonQueryAsync();
        }
        catch { /* non-fatal */ }
    }

    public async Task<List<SystemLog>> GetLogsAsync(string date)
    {
        if (!HasDatabase)
        {
            lock (_logs) return _logs.Where(l => l.Date == date).ToList();
        }
        using var conn = GetConn(); await conn.OpenAsync();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,level,message,date,created_at FROM system_logs WHERE date=@Date ORDER BY created_at DESC";
        AddParam(cmd,"@Date",date);
        return await ReadLogsAsync(cmd);
    }

    public async Task<SystemLog> CreateLogAsync(string level, string message, string date)
    {
        var log = new SystemLog { Id=Ts(), Level=level, Message=message, Date=date, CreatedAt=DateTime.UtcNow };
        if (!HasDatabase) { lock (_logs) _logs.Insert(0, log); return log; }
        using var conn = GetConn(); await conn.OpenAsync();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO system_logs (id,level,message,date) VALUES (@Id,@Level,@Message,@Date)";
        AddParam(cmd,"@Id",log.Id); AddParam(cmd,"@Level",log.Level);
        AddParam(cmd,"@Message",log.Message); AddParam(cmd,"@Date",log.Date);
        await cmd.ExecuteNonQueryAsync();
        return log;
    }

    private static async Task<List<SystemLog>> ReadLogsAsync(DbCommand cmd)
    {
        var list = new List<SystemLog>();
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            list.Add(new() { Id=r.GetString(0), Level=r.GetString(1), Message=r.GetString(2),
                             Date=r.GetString(3), CreatedAt=r.IsDBNull(4) ? null : r.GetDateTime(4) });
        return list;
    }

    // ─── ARTICLES ─────────────────────────────────────────────────────
    public async Task<List<Article>> GetArticlesAsync()
    {
        if (!HasDatabase) { lock (_articles) return _articles.ToList(); }
        using var conn = GetConn(); await conn.OpenAsync();
        var rows = await SelectArticlesAsync(conn, "ORDER BY created_at DESC");
        if (rows.Count == 0)
        {
            foreach (var a in MockData.Articles)
                await InsertArticleAsync(conn, a);
            rows = await SelectArticlesAsync(conn, "ORDER BY created_at DESC");
        }
        return rows;
    }

    public async Task<Article> CreateArticleAsync(Article a)
    {
        if (!HasDatabase)
        {
            string newId;
            lock (_articles)
            {
                var ids = _articles.Select(x => x.Id).ToHashSet();
                int c = 1; while (ids.Contains(c.ToString())) c++;
                newId = c.ToString();
                a.Id = newId;
            }

            if (_s3Storage != null && !string.IsNullOrEmpty(a.AttachmentData) && !a.AttachmentData.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                a.AttachmentData = await _s3Storage.UploadBase64Async(a.AttachmentData, $"{a.Id}-{(a.AttachmentName ?? "attachment")}");
            }

            lock (_articles)
            {
                _articles.Insert(0, a);
            }
            return a;
        }
        using var conn = GetConn(); await conn.OpenAsync();
        using var idCmd = conn.CreateCommand();
        idCmd.CommandText = "SELECT id FROM articles";
        var ids2 = new HashSet<string>();
        using (var r = await idCmd.ExecuteReaderAsync()) while (await r.ReadAsync()) ids2.Add(r.GetString(0));
        int cand = 1; while (ids2.Contains(cand.ToString())) cand++;
        a.Id = cand.ToString();
        await InsertArticleAsync(conn, a);
        return a;
    }

    public async Task<Article?> UpdateArticleAsync(string id, Article patch)
    {
        if (!HasDatabase)
        {
            var ix = _articles.FindIndex(x => x.Id == id);
            if (ix < 0) return null;
            var e = _articles[ix];

            string? newAttachmentData = patch.AttachmentData;
            if (newAttachmentData != null && _s3Storage != null && !newAttachmentData.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                newAttachmentData = await _s3Storage.UploadBase64Async(newAttachmentData, $"{id}-{(patch.AttachmentName ?? e.AttachmentName ?? "attachment")}");
            }

            lock (_articles)
            {
                if (!string.IsNullOrEmpty(patch.Title)) e.Title = patch.Title;
                if (!string.IsNullOrEmpty(patch.Excerpt)) e.Excerpt = patch.Excerpt;
                if (patch.Content != null) e.Content = patch.Content;
                if (!string.IsNullOrEmpty(patch.Author)) e.Author = patch.Author;
                if (!string.IsNullOrEmpty(patch.Date)) e.Date = patch.Date;
                if (patch.Views > 0) e.Views = patch.Views;
                if (!string.IsNullOrEmpty(patch.Category)) e.Category = patch.Category;
                if (!string.IsNullOrEmpty(patch.CategoryColor)) e.CategoryColor = patch.CategoryColor;
                if (patch.CategoryIcon != null) e.CategoryIcon = patch.CategoryIcon;
                if (patch.Badge != null) e.Badge = patch.Badge;
                if (!string.IsNullOrEmpty(patch.Status)) e.Status = patch.Status;
                if (!string.IsNullOrEmpty(patch.AccessLevel)) e.AccessLevel = patch.AccessLevel;
                if (patch.AttachmentName != null) e.AttachmentName = patch.AttachmentName;
                if (newAttachmentData != null) e.AttachmentData = newAttachmentData;
                if (patch.Attachments != null) e.Attachments = patch.Attachments;
            }
            return e;
        }
        using var conn = GetConn(); await conn.OpenAsync();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"UPDATE articles SET
            title=CASE WHEN @Title<>'' THEN @Title ELSE title END,
            excerpt=CASE WHEN @Excerpt<>'' THEN @Excerpt ELSE excerpt END,
            content=COALESCE(@Content,content),
            author=CASE WHEN @Author<>'' THEN @Author ELSE author END,
            date=CASE WHEN @Date<>'' THEN @Date ELSE date END,
            views=CASE WHEN @Views>0 THEN @Views ELSE views END,
            category=CASE WHEN @Category<>'' THEN @Category ELSE category END,
            category_color=CASE WHEN @CategoryColor<>'' THEN @CategoryColor ELSE category_color END,
            category_icon=COALESCE(@CategoryIcon,category_icon),
            badge=COALESCE(@Badge,badge),
            status=CASE WHEN @Status<>'' THEN @Status ELSE status END,
            access_level=CASE WHEN @AccessLevel<>'' THEN @AccessLevel ELSE access_level END,
            attachment_name=COALESCE(@AttachmentName,attachment_name),
            attachment_data=COALESCE(@AttachmentData,attachment_data),
            attachments=COALESCE(@Attachments,attachments)
            WHERE id=@Id";
        AddParam(cmd,"@Title",patch.Title??""); AddParam(cmd,"@Excerpt",patch.Excerpt??"");
        AddParam(cmd,"@Content",patch.Content); AddParam(cmd,"@Author",patch.Author??"");
        AddParam(cmd,"@Date",patch.Date??""); AddParam(cmd,"@Views",patch.Views);
        AddParam(cmd,"@Category",patch.Category??""); AddParam(cmd,"@CategoryColor",patch.CategoryColor??"");
        AddParam(cmd,"@CategoryIcon",patch.CategoryIcon); AddParam(cmd,"@Badge",patch.Badge);
        AddParam(cmd,"@Status",patch.Status??""); AddParam(cmd,"@AccessLevel",patch.AccessLevel??"");
        // If S3 is configured and the patch contains a base64 attachment, upload it and store the public URL
        if (patch.AttachmentData != null && _s3Storage != null && !patch.AttachmentData.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            patch.AttachmentData = await _s3Storage.UploadBase64Async(patch.AttachmentData, $"{id}-{(patch.AttachmentName ?? "attachment")}");
        }
        AddParam(cmd,"@AttachmentName",patch.AttachmentName); AddParam(cmd,"@AttachmentData",patch.AttachmentData);
        AddParam(cmd,"@Attachments",patch.Attachments); AddParam(cmd,"@Id",id);
        await cmd.ExecuteNonQueryAsync();
        var rows = await SelectArticlesAsync(conn, "WHERE id=@Id", ("@Id", id));
        return rows.FirstOrDefault();
    }

    public async Task DeleteArticleAsync(string id)
    {
        if (!HasDatabase) { lock (_articles) _articles.RemoveAll(a => a.Id == id); return; }
        using var conn = GetConn(); await conn.OpenAsync();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM articles WHERE id=@Id";
        AddParam(cmd,"@Id",id);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<List<Article>> GetPublicArticlesAsync()
    {
        if (!HasDatabase) { lock (_articles) return _articles.Where(a => a.Status == "Published").ToList(); }
        using var conn = GetConn(); await conn.OpenAsync();
        return await SelectArticlesAsync(conn, "WHERE status='Published' ORDER BY created_at DESC");
    }

    private async Task InsertArticleAsync(DbConnection conn, Article a)
    {
        // If S3 is configured and attachment data is present as base64, upload it and replace with the public URL
        if (_s3Storage != null && !string.IsNullOrEmpty(a.AttachmentData) && !a.AttachmentData.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            a.AttachmentData = await _s3Storage.UploadBase64Async(a.AttachmentData, $"{a.Id}-{(a.AttachmentName ?? "attachment")}");
        }

        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"INSERT INTO articles (id,title,excerpt,content,author,date,views,category,category_color,category_icon,badge,status,access_level,attachment_name,attachment_data,attachments)
            VALUES (@Id,@Title,@Excerpt,@Content,@Author,@Date,@Views,@Category,@CategoryColor,@CategoryIcon,@Badge,@Status,@AccessLevel,@AttachmentName,@AttachmentData,@Attachments)
            ON CONFLICT(id) DO NOTHING";
        AddParam(cmd,"@Id",a.Id); AddParam(cmd,"@Title",a.Title); AddParam(cmd,"@Excerpt",a.Excerpt);
        AddParam(cmd,"@Content",a.Content); AddParam(cmd,"@Author",a.Author); AddParam(cmd,"@Date",a.Date);
        AddParam(cmd,"@Views",a.Views); AddParam(cmd,"@Category",a.Category);
        AddParam(cmd,"@CategoryColor",a.CategoryColor); AddParam(cmd,"@CategoryIcon",a.CategoryIcon);
        AddParam(cmd,"@Badge",a.Badge); AddParam(cmd,"@Status",a.Status);
        AddParam(cmd,"@AccessLevel",a.AccessLevel ?? "Public");
        AddParam(cmd,"@AttachmentName",a.AttachmentName); AddParam(cmd,"@AttachmentData",a.AttachmentData);
        AddParam(cmd,"@Attachments",a.Attachments);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<List<Article>> SelectArticlesAsync(DbConnection conn, string clause, params (string, object?)[] parms)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT id,title,excerpt,content,author,date,views,category,category_color,category_icon,badge,status,access_level,attachment_name,attachment_data,attachments,created_at FROM articles {clause}";
        foreach (var (k,v) in parms) AddParam(cmd,k,v);
        var list = new List<Article>();
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            list.Add(new() {
                Id=r.GetString(0), Title=r.GetString(1), Excerpt=r.GetString(2),
                Content=r.IsDBNull(3)?null:r.GetString(3), Author=r.GetString(4),
                Date=r.GetString(5), Views=r.IsDBNull(6)?0:r.GetInt32(6),
                Category=r.GetString(7), CategoryColor=r.GetString(8),
                CategoryIcon=r.IsDBNull(9)?null:r.GetString(9),
                Badge=r.IsDBNull(10)?null:r.GetString(10), Status=r.GetString(11),
                AccessLevel=r.IsDBNull(12)?"Public":r.GetString(12),
                AttachmentName=r.IsDBNull(13)?null:r.GetString(13),
                AttachmentData=r.IsDBNull(14)?null:r.GetString(14),
                Attachments=r.IsDBNull(15)?null:r.GetString(15),
                CreatedAt=r.IsDBNull(16)?null:r.GetDateTime(16) });
        return list;
    }

    // ─── CATEGORIES ───────────────────────────────────────────────────
    public async Task<List<Category>> GetCategoriesAsync()
    {
        if (!HasDatabase) { lock (_categories) return _categories.ToList(); }
        using var conn = GetConn(); await conn.OpenAsync();
        var rows = await SelectCategoriesAsync(conn);
        if (rows.Count == 0)
        {
            foreach (var cat in MockData.Categories) await InsertCategoryAsync(conn, cat);
            rows = await SelectCategoriesAsync(conn);
        }
        return rows;
    }

    public async Task<Category> CreateCategoryAsync(Category cat)
    {
        if (!HasDatabase)
        {
            cat.Id = Ts();
            lock (_categories) _categories.Add(cat);
            return cat;
        }
        cat.Id = Ts();
        using var conn = GetConn(); await conn.OpenAsync();
        await InsertCategoryAsync(conn, cat);
        return cat;
    }

    private static async Task InsertCategoryAsync(DbConnection conn, Category cat)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO categories (id,title,filter_category,icon,count,color_class,grp) VALUES (@Id,@Title,@FilterCategory,@Icon,@Count,@ColorClass,@Group) ON CONFLICT(id) DO NOTHING";
        AddParam(cmd,"@Id",cat.Id); AddParam(cmd,"@Title",cat.Title);
        AddParam(cmd,"@FilterCategory",cat.FilterCategory); AddParam(cmd,"@Icon",cat.Icon);
        AddParam(cmd,"@Count",cat.Count); AddParam(cmd,"@ColorClass",cat.ColorClass);
        AddParam(cmd,"@Group",cat.Group);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<List<Category>> SelectCategoriesAsync(DbConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,title,filter_category,icon,count,color_class,grp FROM categories";
        var list = new List<Category>();
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            list.Add(new() { Id=r.GetString(0), Title=r.GetString(1), FilterCategory=r.GetString(2),
                             Icon=r.GetString(3), Count=r.IsDBNull(4)?null:r.GetString(4),
                             ColorClass=r.GetString(5), Group=r.GetString(6) });
        return list;
    }

    // ─── USERS ────────────────────────────────────────────────────────
    public async Task<User?> GetUserByEmailAsync(string email)
    {
        if (!HasDatabase) { lock (_users) return _users.FirstOrDefault(u => u.Email == email); }
        using var conn = GetConn(); await conn.OpenAsync();
        return await SelectUserAsync(conn, "WHERE email=@P", email);
    }

    public async Task<User?> GetUserByApiKeyAsync(string apiKey)
    {
        if (!HasDatabase) { lock (_users) return _users.FirstOrDefault(u => u.ApiKey == apiKey); }
        using var conn = GetConn(); await conn.OpenAsync();
        return await SelectUserAsync(conn, "WHERE api_key=@P", apiKey);
    }

    public async Task<bool> EmailExistsAsync(string email)
    {
        if (!HasDatabase) { lock (_users) return _users.Any(u => u.Email == email); }
        using var conn = GetConn(); await conn.OpenAsync();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(1) FROM users WHERE email=@Email";
        AddParam(cmd,"@Email",email);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync()) > 0;
    }

    public async Task<UserPublic> CreateUserAsync(User user)
    {
        if (!HasDatabase)
        {
            lock (_users) _users.Add(user);
            return new() { Id=user.Id, Email=user.Email, Name=user.Name, Role=user.Role };
        }
        using var conn = GetConn(); await conn.OpenAsync();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO users (id,email,password,name,role) VALUES (@Id,@Email,@Password,@Name,@Role)";
        AddParam(cmd,"@Id",user.Id); AddParam(cmd,"@Email",user.Email);
        AddParam(cmd,"@Password",user.Password); AddParam(cmd,"@Name",user.Name); AddParam(cmd,"@Role",user.Role);
        await cmd.ExecuteNonQueryAsync();
        return new() { Id=user.Id, Email=user.Email, Name=user.Name, Role=user.Role };
    }

    public async Task<List<UserPublic>> GetAllUsersAsync()
    {
        if (!HasDatabase) { lock (_users) return _users.Select(u => new UserPublic { Id=u.Id, Email=u.Email, Name=u.Name, Role=u.Role }).ToList(); }
        using var conn = GetConn(); await conn.OpenAsync();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id,email,name,role FROM users";
        var list = new List<UserPublic>();
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            list.Add(new() { Id=r.GetString(0), Email=r.GetString(1), Name=r.GetString(2), Role=r.GetString(3) });
        return list;
    }

    public async Task<UserPublic?> UpdateUserRoleAsync(string id, string role)
    {
        if (!HasDatabase)
        {
            lock (_users)
            {
                var u = _users.FirstOrDefault(x => x.Id == id);
                if (u != null) u.Role = role;
                return u == null ? null : new() { Id=u.Id, Email=u.Email, Name=u.Name, Role=u.Role };
            }
        }
        using var conn = GetConn(); await conn.OpenAsync();
        using var upd = conn.CreateCommand();
        upd.CommandText = "UPDATE users SET role=@Role WHERE id=@Id";
        AddParam(upd,"@Role",role); AddParam(upd,"@Id",id);
        await upd.ExecuteNonQueryAsync();
        using var sel = conn.CreateCommand();
        sel.CommandText = "SELECT id,email,name,role FROM users WHERE id=@Id";
        AddParam(sel,"@Id",id);
        using var r = await sel.ExecuteReaderAsync();
        if (!await r.ReadAsync()) return null;
        return new() { Id=r.GetString(0), Email=r.GetString(1), Name=r.GetString(2), Role=r.GetString(3) };
    }

    public async Task DeleteUserAsync(string id)
    {
        if (!HasDatabase) { lock (_users) _users.RemoveAll(u => u.Id == id); return; }
        using var conn = GetConn(); await conn.OpenAsync();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM users WHERE id=@Id";
        AddParam(cmd,"@Id",id);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<string> GenerateApiKeyAsync(string userId)
    {
        var key = "ied_" + Guid.NewGuid().ToString("N")[..10] + DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString("x");
        if (!HasDatabase)
        {
            lock (_users)
            {
                var u = _users.FirstOrDefault(x => x.Id == userId);
                if (u != null) u.ApiKey = key;
            }
            return key;
        }
        using var conn = GetConn(); await conn.OpenAsync();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE users SET api_key=@Key WHERE id=@Id";
        AddParam(cmd,"@Key",key); AddParam(cmd,"@Id",userId);
        await cmd.ExecuteNonQueryAsync();
        return key;
    }

    private static async Task<User?> SelectUserAsync(DbConnection conn, string clause, string paramValue)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT id,email,password,name,role,api_key,created_at FROM users {clause}";
        AddParam(cmd,"@P",paramValue);
        using var r = await cmd.ExecuteReaderAsync();
        if (!await r.ReadAsync()) return null;
        return new() { Id=r.GetString(0), Email=r.GetString(1), Password=r.GetString(2),
                       Name=r.GetString(3), Role=r.GetString(4),
                       ApiKey=r.IsDBNull(5)?null:r.GetString(5),
                       CreatedAt=r.IsDBNull(6)?null:r.GetDateTime(6) };
    }

    private static string Ts() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();
}
