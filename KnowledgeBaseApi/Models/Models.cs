using System.Text.Json.Serialization;

namespace KnowledgeBaseApi.Models;

public class Article
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Excerpt { get; set; } = "";
    public string? Content { get; set; }
    public string Author { get; set; } = "";
    public string Date { get; set; } = "";
    public int Views { get; set; } = 0;
    public string Category { get; set; } = "";
    public string CategoryColor { get; set; } = "";
    public string? CategoryIcon { get; set; }
    public string? Badge { get; set; }
    public string Status { get; set; } = "";
    public string AccessLevel { get; set; } = "Public";
    public string? AttachmentName { get; set; }
    public string? AttachmentData { get; set; }
    public string? Attachments { get; set; }
    public DateTime? CreatedAt { get; set; }

    public Article Clone() => (Article)MemberwiseClone();
}

public class Category
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string FilterCategory { get; set; } = "";
    public string Icon { get; set; } = "";
    public string? Count { get; set; }
    public string ColorClass { get; set; } = "";
    public string Group { get; set; } = "";

    public Category Clone() => (Category)MemberwiseClone();
}

public class User
{
    public string Id { get; set; } = "";
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
    public string Name { get; set; } = "";
    public string Role { get; set; } = "NEO";
    public string? ApiKey { get; set; }
    public DateTime? CreatedAt { get; set; }
}

public class UserPublic
{
    public string Id { get; set; } = "";
    public string Email { get; set; } = "";
    public string Name { get; set; } = "";
    public string Role { get; set; } = "";
    public string? ApiKey { get; set; }
}

public class SystemLog
{
    public string Id { get; set; } = "";
    public string Level { get; set; } = "";
    public string Message { get; set; } = "";
    public string Date { get; set; } = "";
    public DateTime? CreatedAt { get; set; }
}

// Request DTOs
public record SignUpRequest(string Email, string Password, string Name, string? Role);
public record SignInRequest(string Email, string Password);
public record GenerateKeyRequest(string UserId);
public record UpdateRoleRequest(string Role);
public record CreateLogRequest(string Level, string Message, string Date);
public record CreateCategoryRequest(string Title, string FilterCategory, string Icon, string? Count, string ColorClass, string Group);
