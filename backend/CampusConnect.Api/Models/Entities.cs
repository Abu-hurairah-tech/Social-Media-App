namespace CampusConnect.Api.Models;

public sealed class CampusDatabase
{
    public List<UserEntity> Users { get; set; } = new();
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
    public List<UserSessionEntity> Sessions { get; set; } = new();
    public List<SecurityAuditEntity> SecurityAuditLogs { get; set; } = new();
    public List<ContentReportEntity> Reports { get; set; } = new();
    public List<UploadedFileEntity> UploadedFiles { get; set; } = new();
    public string LastUpdated { get; set; } = DateTime.UtcNow.ToString("O");
}

public sealed class UserEntity
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Headline { get; set; } = string.Empty;
    public string Major { get; set; } = "Computer Science";
    public string Department { get; set; } = "School of Computing";
    public string Semester { get; set; } = "Fall 2026";
    public string University { get; set; } = "Punjab University";
    public string Year { get; set; } = "Freshman";
    public string Bio { get; set; } = string.Empty;
    public string Avatar { get; set; } = "assets/images/avatar-1.svg";
    public string CoverImage { get; set; } = "assets/images/cover-default.svg";
    public string StudentId { get; set; } = string.Empty;
    public string Gpa { get; set; } = "3.50";
    public string Location { get; set; } = "Campus Science Center";
    public List<string> Skills { get; set; } = new();
    public List<string> Courses { get; set; } = new();
    public List<string> Friends { get; set; } = new();
    public List<string> SavedPostIds { get; set; } = new();
    public Dictionary<string, List<string>> SkillEndorsements { get; set; } = new();
    public bool OpenToOpportunities { get; set; } = true;

    // RBAC & Scholar Verification
    public string Role { get; set; } = "Student";
    public bool IsVerifiedScholar { get; set; }

    // Email verification & password reset (never exposed in UserDto except EmailVerified)
    public bool EmailVerified { get; set; }
    public string? EmailVerificationCodeHash { get; set; }
    public string? EmailVerificationExpiresUtc { get; set; }
    public string? PasswordResetTokenHash { get; set; }
    public string? PasswordResetExpiresUtc { get; set; }

    // Enterprise security fields (never exposed in UserDto except TwoFactorEnabled)
    public bool TwoFactorEnabled { get; set; }
    public string? TwoFactorSecret { get; set; }
    public string? PendingTwoFactorSecret { get; set; }
    public List<string> RecoveryCodes { get; set; } = new();
    public int FailedLoginAttempts { get; set; }
    public string? LockoutEndUtc { get; set; }

    public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("O");
}

public sealed class OriginalPostEmbed
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string AuthorId { get; set; } = string.Empty;
    public string CourseCode { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;

    public OriginalPostEmbed Clone() => new()
    {
        Id = Id,
        Title = Title,
        AuthorId = AuthorId,
        CourseCode = CourseCode,
        Content = Content
    };
}

public sealed class PostEntity
{
    public string Id { get; set; } = string.Empty;
    public string AuthorId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string CourseCode { get; set; } = "GEN101";
    public List<string> Tags { get; set; } = new();
    public string Content { get; set; } = string.Empty;
    public string Media { get; set; } = string.Empty;
    public string? CodeSnippet { get; set; }
    public Dictionary<string, List<string>> Reactions { get; set; } = CreateEmptyReactions();
    public int CommentsCount { get; set; }
    public int SharesCount { get; set; }
    public string? GroupId { get; set; }
    public string? OriginalPostId { get; set; }
    public OriginalPostEmbed? OriginalPost { get; set; }
    public List<CommentEntity> Comments { get; set; } = new();
    public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("O");

    public static Dictionary<string, List<string>> CreateEmptyReactions() => new()
    {
        ["like"] = new List<string>(),
        ["heart"] = new List<string>(),
        ["celebrate"] = new List<string>(),
        ["idea"] = new List<string>(),
        ["thinking"] = new List<string>()
    };

    public PostEntity Clone()
    {
        var clonedReactions = CreateEmptyReactions();
        if (Reactions is not null)
        {
            foreach (var kv in Reactions)
            {
                clonedReactions[kv.Key] = kv.Value is not null ? new List<string>(kv.Value) : new List<string>();
            }
        }

        return new PostEntity
        {
            Id = Id,
            AuthorId = AuthorId,
            Title = Title,
            CourseCode = CourseCode,
            Tags = Tags is not null ? new List<string>(Tags) : new List<string>(),
            Content = Content,
            Media = Media,
            CodeSnippet = CodeSnippet,
            Reactions = clonedReactions,
            CommentsCount = CommentsCount,
            SharesCount = SharesCount,
            GroupId = GroupId,
            OriginalPostId = OriginalPostId,
            OriginalPost = OriginalPost?.Clone(),
            Comments = Comments is not null ? Comments.Select(c => c.Clone()).ToList() : new List<CommentEntity>(),
            CreatedAt = CreatedAt
        };
    }
}

public sealed class CommentEntity
{
    public string Id { get; set; } = string.Empty;
    public string PostId { get; set; } = string.Empty;
    public string AuthorId { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public string? ParentCommentId { get; set; }
    public string? ParentId { get; set; }
    public Dictionary<string, List<string>> Reactions { get; set; } = new()
    {
        ["like"] = new List<string>()
    };
    public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("O");
    public string? UpdatedAt { get; set; }

    public CommentEntity Clone()
    {
        var clonedReactions = new Dictionary<string, List<string>>();
        if (Reactions is not null)
        {
            foreach (var kv in Reactions)
            {
                clonedReactions[kv.Key] = kv.Value is not null ? new List<string>(kv.Value) : new List<string>();
            }
        }
        if (!clonedReactions.ContainsKey("like"))
        {
            clonedReactions["like"] = new List<string>();
        }

        return new CommentEntity
        {
            Id = Id,
            PostId = PostId,
            AuthorId = AuthorId,
            Text = Text,
            ParentCommentId = ParentCommentId,
            ParentId = ParentId,
            Reactions = clonedReactions,
            CreatedAt = CreatedAt,
            UpdatedAt = UpdatedAt
        };
    }
}

public sealed class FriendRequestEntity
{
    public string Id { get; set; } = string.Empty;
    public string SenderId { get; set; } = string.Empty;
    public string ReceiverId { get; set; } = string.Empty;
    public string Status { get; set; } = "pending";
    public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("O");

    public FriendRequestEntity Clone() => new()
    {
        Id = Id,
        SenderId = SenderId,
        ReceiverId = ReceiverId,
        Status = Status,
        CreatedAt = CreatedAt
    };
}

public sealed class ConversationEntity
{
    public string Id { get; set; } = string.Empty;
    public string Type { get; set; } = "direct";
    public List<string> Participants { get; set; } = new();
    public string Name { get; set; } = string.Empty;
    public string LastMessage { get; set; } = string.Empty;
    public string LastMessageSnippet { get; set; } = string.Empty;
    public string LastMessageTimestamp { get; set; } = DateTime.UtcNow.ToString("O");
    public int UnreadCount { get; set; }
    public Dictionary<string, int> UnreadByUser { get; set; } = new();

    public ConversationEntity Clone() => new()
    {
        Id = Id,
        Type = Type,
        Participants = Participants is not null ? new List<string>(Participants) : new List<string>(),
        Name = Name,
        LastMessage = LastMessage,
        LastMessageSnippet = LastMessageSnippet,
        LastMessageTimestamp = LastMessageTimestamp,
        UnreadCount = UnreadCount,
        UnreadByUser = UnreadByUser is not null ? new Dictionary<string, int>(UnreadByUser) : new Dictionary<string, int>()
    };

    public ConversationEntity CloneForUser(string? userId)
    {
        var copy = Clone();
        if (!string.IsNullOrWhiteSpace(userId) && copy.UnreadByUser.TryGetValue(userId, out var userUnread))
        {
            copy.UnreadCount = userUnread;
        }
        return copy;
    }
}

public sealed class MessageEntity
{
    public string Id { get; set; } = string.Empty;
    public string ConversationId { get; set; } = string.Empty;
    public string SenderId { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public List<string> ReadBy { get; set; } = new();
    public string Timestamp { get; set; } = DateTime.UtcNow.ToString("O");

    public MessageEntity Clone() => new()
    {
        Id = Id,
        ConversationId = ConversationId,
        SenderId = SenderId,
        Text = Text,
        ReadBy = ReadBy is not null ? new List<string>(ReadBy) : new List<string>(),
        Timestamp = Timestamp
    };
}

public sealed class GroupEntity
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Category { get; set; } = "Academic";
    public string Description { get; set; } = string.Empty;
    public string Banner { get; set; } = "assets/images/cover-default.svg";
    public List<string> Members { get; set; } = new();
    public int PostCount { get; set; }
    public string CreatorId { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("O");

    public GroupEntity Clone() => new()
    {
        Id = Id,
        Name = Name,
        Code = Code,
        Category = Category,
        Description = Description,
        Banner = Banner,
        Members = Members is not null ? new List<string>(Members) : new List<string>(),
        PostCount = PostCount,
        CreatorId = CreatorId,
        CreatedAt = CreatedAt
    };
}

public sealed class MarketplaceItemEntity
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Category { get; set; } = "Textbooks";
    public double Price { get; set; }
    public string Condition { get; set; } = "Good";
    public string CourseCode { get; set; } = "GEN101";
    public string SellerId { get; set; } = string.Empty;
    public string SellerName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Image { get; set; } = "assets/images/project-1.svg";
    public string Status { get; set; } = "available";
    public bool IsSold { get; set; }
    public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("O");

    public MarketplaceItemEntity Clone() => new()
    {
        Id = Id,
        Title = Title,
        Category = Category,
        Price = Price,
        Condition = Condition,
        CourseCode = CourseCode,
        SellerId = SellerId,
        SellerName = SellerName,
        Description = Description,
        Image = Image,
        Status = Status,
        IsSold = IsSold,
        CreatedAt = CreatedAt
    };
}

public sealed class AdCampaignEntity
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string SponsorName { get; set; } = string.Empty;
    public string Tagline { get; set; } = string.Empty;
    public string TargetAudience { get; set; } = "All Students";
    public string Placement { get; set; } = "feed";
    public double BudgetTotal { get; set; } = 100.0;
    public double BudgetSpent { get; set; }
    public int Clicks { get; set; }
    public int Impressions { get; set; }
    public string Status { get; set; } = "active";
    public string CtaText { get; set; } = "Learn More";
    public string CtaLink { get; set; } = "#";
    public string Badge { get; set; } = "Sponsored";
    public string Image { get; set; } = "assets/images/cover-default.svg";
    public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("O");

    public AdCampaignEntity Clone() => new()
    {
        Id = Id,
        Title = Title,
        SponsorName = SponsorName,
        Tagline = Tagline,
        TargetAudience = TargetAudience,
        Placement = Placement,
        BudgetTotal = BudgetTotal,
        BudgetSpent = BudgetSpent,
        Clicks = Clicks,
        Impressions = Impressions,
        Status = Status,
        CtaText = CtaText,
        CtaLink = CtaLink,
        Badge = Badge,
        Image = Image,
        CreatedAt = CreatedAt
    };
}

public sealed class OrderEntity
{
    public string Id { get; set; } = string.Empty;
    public string TransactionId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string? ItemId { get; set; }
    public List<string> ItemIds { get; set; } = new();
    public string? AdId { get; set; }
    public string ItemTitle { get; set; } = string.Empty;
    public double Amount { get; set; }
    public string PaymentMethod { get; set; } = "Student Campus Card";
    public string DeliveryType { get; set; } = "Campus Pickup";
    public string Status { get; set; } = "Completed";
    public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("O");

    public OrderEntity Clone() => new()
    {
        Id = Id,
        TransactionId = TransactionId,
        UserId = UserId,
        ItemId = ItemId,
        ItemIds = ItemIds is not null ? new List<string>(ItemIds) : new List<string>(),
        AdId = AdId,
        ItemTitle = ItemTitle,
        Amount = Amount,
        PaymentMethod = PaymentMethod,
        DeliveryType = DeliveryType,
        Status = Status,
        CreatedAt = CreatedAt
    };
}

public sealed class UserSessionEntity
{
    public string Id { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string RefreshTokenHash { get; set; } = string.Empty;
    public string UserAgent { get; set; } = "Unknown Browser";
    public string IpAddress { get; set; } = "unknown";
    public bool IsRevoked { get; set; }
    public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("O");
    public string LastUsedAt { get; set; } = DateTime.UtcNow.ToString("O");
    public string ExpiresAt { get; set; } = DateTime.UtcNow.AddDays(30).ToString("O");

    public UserSessionEntity Clone() => new()
    {
        Id = Id,
        UserId = UserId,
        RefreshTokenHash = RefreshTokenHash,
        UserAgent = UserAgent,
        IpAddress = IpAddress,
        IsRevoked = IsRevoked,
        CreatedAt = CreatedAt,
        LastUsedAt = LastUsedAt,
        ExpiresAt = ExpiresAt
    };
}

public sealed class SecurityAuditEntity
{
    public string Id { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string IpAddress { get; set; } = "unknown";
    public string UserAgent { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("O");

    public SecurityAuditEntity Clone() => new()
    {
        Id = Id,
        UserId = UserId,
        EventType = EventType,
        Details = Details,
        IpAddress = IpAddress,
        UserAgent = UserAgent,
        CreatedAt = CreatedAt
    };
}

public sealed class NotificationEntity
{
    public string Id { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string ActorId { get; set; } = string.Empty;
    public string ActorName { get; set; } = string.Empty;
    public string Type { get; set; } = "system";
    public string Message { get; set; } = string.Empty;
    public string Link { get; set; } = "#";
    public bool IsRead { get; set; }
    public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("O");

    public NotificationEntity Clone() => new()
    {
        Id = Id,
        UserId = UserId,
        ActorId = ActorId,
        ActorName = ActorName,
        Type = Type,
        Message = Message,
        Link = Link,
        IsRead = IsRead,
        CreatedAt = CreatedAt
    };
}

public sealed class OpportunityEntity
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Organization { get; set; } = string.Empty;
    public string Type { get; set; } = "Internship";
    public string Location { get; set; } = "Campus / Hybrid";
    public string Stipend { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Deadline { get; set; } = string.Empty;
    public List<string> RequiredSkills { get; set; } = new();
    public string PostedById { get; set; } = string.Empty;
    public string PostedByName { get; set; } = string.Empty;
    public List<string> ApplicantIds { get; set; } = new();
    public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("O");

    public OpportunityEntity Clone() => new()
    {
        Id = Id,
        Title = Title,
        Organization = Organization,
        Type = Type,
        Location = Location,
        Stipend = Stipend,
        Description = Description,
        Deadline = Deadline,
        RequiredSkills = RequiredSkills is not null ? new List<string>(RequiredSkills) : new List<string>(),
        PostedById = PostedById,
        PostedByName = PostedByName,
        ApplicantIds = ApplicantIds is not null ? new List<string>(ApplicantIds) : new List<string>(),
        CreatedAt = CreatedAt
    };
}

public sealed class ContentReportEntity
{
    public string Id { get; set; } = string.Empty;
    public string TargetType { get; set; } = "post"; // "post" | "comment"
    public string TargetId { get; set; } = string.Empty;
    public string? PostId { get; set; }
    public string TargetPreview { get; set; } = string.Empty;
    public string ReporterId { get; set; } = string.Empty;
    public string ReporterName { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string Status { get; set; } = "pending"; // "pending" | "resolved" | "dismissed"
    public string? ResolvedById { get; set; }
    public string? ResolutionNote { get; set; }
    public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("O");
    public string? ResolvedAt { get; set; }

    public ContentReportEntity Clone() => new()
    {
        Id = Id,
        TargetType = TargetType,
        TargetId = TargetId,
        PostId = PostId,
        TargetPreview = TargetPreview,
        ReporterId = ReporterId,
        ReporterName = ReporterName,
        Reason = Reason,
        Status = Status,
        ResolvedById = ResolvedById,
        ResolutionNote = ResolutionNote,
        CreatedAt = CreatedAt,
        ResolvedAt = ResolvedAt
    };
}

public sealed class UploadedFileEntity
{
    public string Id { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public string StoredFileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string UploaderId { get; set; } = string.Empty;
    public string Category { get; set; } = "post";
    public string Url { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = DateTime.UtcNow.ToString("O");

    public UploadedFileEntity Clone() => new()
    {
        Id = Id,
        OriginalFileName = OriginalFileName,
        StoredFileName = StoredFileName,
        ContentType = ContentType,
        SizeBytes = SizeBytes,
        UploaderId = UploaderId,
        Category = Category,
        Url = Url,
        CreatedAt = CreatedAt
    };
}
