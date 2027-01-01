namespace CampusConnect.Api.Models;

public sealed class UserDto
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Headline { get; set; } = string.Empty;
    public string Major { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
    public string Semester { get; set; } = string.Empty;
    public string University { get; set; } = string.Empty;
    public string Year { get; set; } = string.Empty;
    public string Bio { get; set; } = string.Empty;
    public string Avatar { get; set; } = string.Empty;
    public string CoverImage { get; set; } = string.Empty;
    public string StudentId { get; set; } = string.Empty;
    public string Gpa { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public List<string> Skills { get; set; } = new();
    public List<string> Courses { get; set; } = new();
    public List<string> Friends { get; set; } = new();
    public List<string> SavedPostIds { get; set; } = new();
    public Dictionary<string, List<string>> SkillEndorsements { get; set; } = new();
    public bool OpenToOpportunities { get; set; }
    public string Role { get; set; } = "Student";
    public bool IsVerifiedScholar { get; set; }
    public bool EmailVerified { get; set; }
    public bool TwoFactorEnabled { get; set; }
    public string CreatedAt { get; set; } = string.Empty;

    public static UserDto FromEntity(UserEntity u)
    {
        var endorsements = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        if (u.SkillEndorsements is not null)
        {
            foreach (var kv in u.SkillEndorsements)
            {
                endorsements[kv.Key] = kv.Value is not null ? new List<string>(kv.Value) : new List<string>();
            }
        }

        return new()
        {
            Id = u.Id,
            Name = u.Name,
            Email = u.Email,
            Headline = u.Headline,
            Major = u.Major,
            Department = u.Department,
            Semester = u.Semester,
            University = u.University,
            Year = u.Year,
            Bio = u.Bio,
            Avatar = u.Avatar,
            CoverImage = u.CoverImage,
            StudentId = u.StudentId,
            Gpa = u.Gpa,
            Location = u.Location,
            Skills = u.Skills is not null ? new List<string>(u.Skills) : new List<string>(),
            Courses = u.Courses is not null ? new List<string>(u.Courses) : new List<string>(),
            Friends = u.Friends is not null ? new List<string>(u.Friends) : new List<string>(),
            SavedPostIds = u.SavedPostIds is not null ? new List<string>(u.SavedPostIds) : new List<string>(),
            SkillEndorsements = endorsements,
            OpenToOpportunities = u.OpenToOpportunities,
            Role = string.IsNullOrWhiteSpace(u.Role) ? "Student" : u.Role,
            IsVerifiedScholar = u.IsVerifiedScholar,
            EmailVerified = u.EmailVerified,
            TwoFactorEnabled = u.TwoFactorEnabled,
            CreatedAt = u.CreatedAt
        };
    }
}

public sealed class UserSessionDto
{
    public string Id { get; set; } = string.Empty;
    public string UserAgent { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
    public string LastUsedAt { get; set; } = string.Empty;
    public string ExpiresAt { get; set; } = string.Empty;
    public bool IsCurrent { get; set; }

    public static UserSessionDto FromEntity(UserSessionEntity s, string? currentSessionId) => new()
    {
        Id = s.Id,
        UserAgent = s.UserAgent,
        IpAddress = s.IpAddress,
        CreatedAt = s.CreatedAt,
        LastUsedAt = s.LastUsedAt,
        ExpiresAt = s.ExpiresAt,
        IsCurrent = !string.IsNullOrWhiteSpace(currentSessionId) &&
                    string.Equals(s.Id, currentSessionId, StringComparison.Ordinal)
    };
}

public sealed class LoginRequest
{
    public string? Identifier { get; set; }
    public string? Email { get; set; }
    public string? Password { get; set; }
    public string? TwoFactorCode { get; set; }
}

public sealed class RegisterRequest
{
    public string? Id { get; set; }
    public string? Name { get; set; }
    public string? Email { get; set; }
    public string? Password { get; set; }
    public string? Headline { get; set; }
    public string? Major { get; set; }
    public string? Department { get; set; }
    public string? Semester { get; set; }
    public string? University { get; set; }
    public string? Year { get; set; }
    public string? Bio { get; set; }
    public string? Avatar { get; set; }
    public string? CoverImage { get; set; }
    public string? StudentId { get; set; }
    public string? Gpa { get; set; }
    public string? Location { get; set; }
    public List<string>? Skills { get; set; }
    public List<string>? Courses { get; set; }
}

public sealed class DemoTokenRequest
{
    public string? UserId { get; set; }
}

public sealed class AuthResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public UserDto? User { get; set; }
    public string? Token { get; set; }
    public string? RefreshToken { get; set; }
    public string? SessionId { get; set; }
    public bool RequiresTwoFactor { get; set; }
}

public sealed class RefreshTokenRequest
{
    public string? RefreshToken { get; set; }
}

public sealed class LogoutRequest
{
    public string? RefreshToken { get; set; }
    public string? SessionId { get; set; }
}

public sealed class TwoFactorVerifyRequest
{
    public string? Code { get; set; }
}

public sealed class TwoFactorDisableRequest
{
    public string? Password { get; set; }
    public string? Code { get; set; }
}

public sealed class EndorseSkillRequest
{
    public string? Skill { get; set; }
}

public sealed class CreateOpportunityRequest
{
    public string? Title { get; set; }
    public string? Organization { get; set; }
    public string? Type { get; set; }
    public string? Location { get; set; }
    public string? Stipend { get; set; }
    public string? Description { get; set; }
    public string? Deadline { get; set; }
    public List<string>? RequiredSkills { get; set; }
}

public sealed class UpdateProfileRequest
{
    public string? Name { get; set; }
    public string? Headline { get; set; }
    public string? Major { get; set; }
    public string? Department { get; set; }
    public string? Semester { get; set; }
    public string? University { get; set; }
    public string? Year { get; set; }
    public string? Bio { get; set; }
    public string? Avatar { get; set; }
    public string? CoverImage { get; set; }
    public string? Gpa { get; set; }
    public string? Location { get; set; }
    public List<string>? Skills { get; set; }
    public List<string>? Courses { get; set; }
    public bool? OpenToOpportunities { get; set; }
}

public sealed class CreatePostRequest
{
    public string? Id { get; set; }
    public string? AuthorId { get; set; }
    public string? Title { get; set; }
    public string? CourseCode { get; set; }
    public List<string>? Tags { get; set; }
    public string? Content { get; set; }
    public string? Media { get; set; }
    public string? CodeSnippet { get; set; }
    public string? GroupId { get; set; }
    public string? OriginalPostId { get; set; }
    public OriginalPostEmbed? OriginalPost { get; set; }
}

public sealed class ToggleReactionRequest
{
    public string? ReactionType { get; set; }
    public string? UserId { get; set; }
}

public sealed class CreateCommentRequest
{
    public string? Id { get; set; }
    public string? AuthorId { get; set; }
    public string? Text { get; set; }
    public string? ParentCommentId { get; set; }
    public string? ParentId { get; set; }
}

public sealed class SharePostRequest
{
    public string? Type { get; set; }
    public string? GroupId { get; set; }
    public string? Title { get; set; }
    public string? Content { get; set; }
    public string? Thought { get; set; }
    public string? Quote { get; set; }
    public bool? ToFeed { get; set; }
    public string? NewPostId { get; set; }
    public string? AuthorId { get; set; }
}

public sealed class FriendRequestCreateDto
{
    public string? Id { get; set; }
    public string? SenderId { get; set; }
    public string? TargetUserId { get; set; }
}

public sealed class FriendRequestRespondDto
{
    public string? Action { get; set; }
}

public sealed class StartConversationRequest
{
    public string? Id { get; set; }
    public string? TargetUserId { get; set; }
    public string? CurrentUserId { get; set; }
}

public sealed class SendMessageRequest
{
    public string? Id { get; set; }
    public string? SenderId { get; set; }
    public string? Text { get; set; }
}

public sealed class CreateGroupRequest
{
    public string? Id { get; set; }
    public string? Name { get; set; }
    public string? Code { get; set; }
    public string? Category { get; set; }
    public string? Description { get; set; }
    public string? Banner { get; set; }
    public string? CreatorId { get; set; }
}

public sealed class CreateMarketplaceItemRequest
{
    public string? Id { get; set; }
    public string? Title { get; set; }
    public string? Category { get; set; }
    public double? Price { get; set; }
    public string? Condition { get; set; }
    public string? CourseCode { get; set; }
    public string? SellerId { get; set; }
    public string? SellerName { get; set; }
    public string? Description { get; set; }
    public string? Image { get; set; }
}

public sealed class UpdateItemStatusRequest
{
    public string? Status { get; set; }
}

public sealed class ChangePasswordRequest
{
    public string? CurrentPassword { get; set; }
    public string? NewPassword { get; set; }
}

public sealed class UpdatePostRequest
{
    public string? Title { get; set; }
    public string? CourseCode { get; set; }
    public List<string>? Tags { get; set; }
    public string? Content { get; set; }
    public string? Media { get; set; }
    public string? CodeSnippet { get; set; }
}

public sealed class UpdateGroupRequest
{
    public string? Name { get; set; }
    public string? Code { get; set; }
    public string? Category { get; set; }
    public string? Description { get; set; }
    public string? Banner { get; set; }
}

public sealed class UpdateMarketplaceItemRequest
{
    public string? Title { get; set; }
    public string? Category { get; set; }
    public double? Price { get; set; }
    public string? Condition { get; set; }
    public string? CourseCode { get; set; }
    public string? Description { get; set; }
    public string? Image { get; set; }
}

public sealed class UpdateAdStatusRequest
{
    public string? Status { get; set; }
}

public sealed class CreateAdCampaignRequest
{
    public string? Id { get; set; }
    public string? Title { get; set; }
    public string? SponsorName { get; set; }
    public string? Tagline { get; set; }
    public string? TargetAudience { get; set; }
    public string? Placement { get; set; }
    public double? BudgetTotal { get; set; }
    public double? Budget { get; set; }
    public string? CtaText { get; set; }
    public string? CtaLink { get; set; }
    public string? Badge { get; set; }
    public string? Image { get; set; }
}

public sealed class CreateOrderRequest
{
    public string? Id { get; set; }
    public string? TransactionId { get; set; }
    public string? UserId { get; set; }
    public string? ItemId { get; set; }
    public List<string>? ItemIds { get; set; }
    public string? AdId { get; set; }
    public string? ItemTitle { get; set; }
    public double? Amount { get; set; }
    public double? Total { get; set; }
    public string? PaymentMethod { get; set; }
    public string? DeliveryType { get; set; }
}

public sealed class BootstrapResponse
{
    public List<UserDto> Users { get; set; } = new();
    public List<PostEntity> Posts { get; set; } = new();
    public List<CommentEntity> Comments { get; set; } = new();
    public List<FriendRequestEntity> FriendRequests { get; set; } = new();
    public List<ConversationEntity> Conversations { get; set; } = new();
    public List<MessageEntity> Messages { get; set; } = new();
    public List<GroupEntity> Groups { get; set; } = new();
    public List<MarketplaceItemEntity> Marketplace { get; set; } = new();
    public List<AdCampaignEntity> AdCampaigns { get; set; } = new();
    public List<OrderEntity> Orders { get; set; } = new();
    public List<NotificationEntity> Notifications { get; set; } = new();
    public List<OpportunityEntity> Opportunities { get; set; } = new();
    public string LastUpdated { get; set; } = string.Empty;
}

public sealed class UpdateCommentRequest
{
    public string? Text { get; set; }
}

public sealed class ChatTypingRequest
{
    public bool? IsTyping { get; set; }
}

public sealed class CreateReportRequest
{
    public string? TargetType { get; set; }
    public string? TargetId { get; set; }
    public string? PostId { get; set; }
    public string? Reason { get; set; }
}

public sealed class ResolveReportRequest
{
    public string? Action { get; set; } // "dismiss" | "remove_content"
    public string? Note { get; set; }
}

public sealed class UpdateUserRoleRequest
{
    public string? Role { get; set; }
    public bool? IsVerifiedScholar { get; set; }
}

public sealed class VerifyEmailConfirmRequest
{
    public string? Code { get; set; }
}

public sealed class ForgotPasswordRequest
{
    public string? Email { get; set; }
}

public sealed class ResetPasswordRequest
{
    public string? Email { get; set; }
    public string? Token { get; set; }
    public string? NewPassword { get; set; }
}
