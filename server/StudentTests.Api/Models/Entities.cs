namespace StudentTests.Api.Models;

public sealed class Topic
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string? Instruction { get; set; }
    public bool BlockScreenCopy { get; set; } = true;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public List<Question> Questions { get; set; } = [];
}

public sealed class Question
{
    public int Id { get; set; }
    public string TopicId { get; set; } = "";
    public Topic Topic { get; set; } = null!;
    public int SortOrder { get; set; }
    public string Type { get; set; } = "single";
    public string Text { get; set; } = "";
    public string? Hint { get; set; }
    public string[] Options { get; set; } = [];
    public int[] CorrectAnswers { get; set; } = [];
    public string[] AcceptedTextAnswers { get; set; } = [];
    public string Explanation { get; set; } = "";
    public string? ImageUrl { get; set; }
}

public sealed class Attempt
{
    public int Id { get; set; }
    public string? TopicId { get; set; }
    public Guid? ClientAttemptId { get; set; }
    public string? PayloadHash { get; set; }
    public string? AttemptType { get; set; }
    public bool? IncludesMemory { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public Topic? Topic { get; set; }
    public int TotalQuestions { get; set; }
    public int CorrectAnswers { get; set; }
    public string FeedbackMode { get; set; } = "each";
    public DateTimeOffset CompletedAt { get; set; }
    public Guid? StudentId { get; set; }
    public AppUser? Student { get; set; }
    public int? MemoryFacesCorrect { get; set; }
    public int? MemoryPlatesCorrect { get; set; }
    public string AnswerDetails { get; set; } = "[]";
}

public sealed class AppUser
{
    public Guid? StudyGroupId { get; set; }
    public Guid Id { get; set; }
    public string Login { get; set; } = "";
    // Kept during the login-field migration so existing accounts retain their old identifier.
    public string Email { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = "student";
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class MobileSession
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public string AccessHash { get; set; } = "";
    public string RefreshHash { get; set; } = "";
    public DateTimeOffset AccessExpiresAt { get; set; }
    public DateTimeOffset RefreshExpiresAt { get; set; }
}
