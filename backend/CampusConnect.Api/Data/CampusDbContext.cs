using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace CampusConnect.Api.Data;

/// <summary>
/// Normalized relational SQLite database context powered by Entity Framework Core 10.
/// Models all CampusConnect domains with explicit primary keys, foreign keys, composite keys,
/// unique constraints, and query indexes.
/// </summary>
public sealed class CampusDbContext : DbContext
{
    public CampusDbContext(DbContextOptions<CampusDbContext> options) : base(options) { }

    public DbSet<UserRow> Users => Set<UserRow>();
    public DbSet<FriendshipRow> Friendships => Set<FriendshipRow>();
    public DbSet<FriendRequestRow> FriendRequests => Set<FriendRequestRow>();
    public DbSet<GroupRow> Groups => Set<GroupRow>();
    public DbSet<GroupMemberRow> GroupMembers => Set<GroupMemberRow>();
    public DbSet<PostRow> Posts => Set<PostRow>();
    public DbSet<PostReactionRow> PostReactions => Set<PostReactionRow>();
    public DbSet<CommentRow> Comments => Set<CommentRow>();
    public DbSet<CommentReactionRow> CommentReactions => Set<CommentReactionRow>();
    public DbSet<ConversationRow> Conversations => Set<ConversationRow>();
    public DbSet<ConversationParticipantRow> ConversationParticipants => Set<ConversationParticipantRow>();
    public DbSet<MessageRow> Messages => Set<MessageRow>();
    public DbSet<MarketplaceItemRow> MarketplaceItems => Set<MarketplaceItemRow>();
    public DbSet<AdCampaignRow> AdCampaigns => Set<AdCampaignRow>();
    public DbSet<OrderRow> Orders => Set<OrderRow>();
    public DbSet<NotificationRow> Notifications => Set<NotificationRow>();
    public DbSet<OpportunityRow> Opportunities => Set<OpportunityRow>();
    public DbSet<SessionRow> Sessions => Set<SessionRow>();
    public DbSet<AuditLogRow> AuditLogs => Set<AuditLogRow>();
    public DbSet<ContentReportRow> ContentReports => Set<ContentReportRow>();
    public DbSet<UploadedFileRow> UploadedFiles => Set<UploadedFileRow>();
    public DbSet<SchemaMigrationRow> SchemaMigrations => Set<SchemaMigrationRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Users
        modelBuilder.Entity<UserRow>(e =>
        {
            e.ToTable("Users");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Email).IsUnique();
            e.HasIndex(x => x.StudentId);
            e.HasIndex(x => x.Role);
        });

        // Friendships (M:N self-join on Users)
        modelBuilder.Entity<FriendshipRow>(e =>
        {
            e.ToTable("Friendships");
            e.HasKey(x => new { x.UserId, x.FriendId });
            e.HasOne<UserRow>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<UserRow>().WithMany().HasForeignKey(x => x.FriendId).OnDelete(DeleteBehavior.Cascade);
        });

        // Friend Requests
        modelBuilder.Entity<FriendRequestRow>(e =>
        {
            e.ToTable("FriendRequests");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.SenderId);
            e.HasIndex(x => x.ReceiverId);
            e.HasOne<UserRow>().WithMany().HasForeignKey(x => x.SenderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<UserRow>().WithMany().HasForeignKey(x => x.ReceiverId).OnDelete(DeleteBehavior.Cascade);
        });

        // Groups & GroupMembers
        modelBuilder.Entity<GroupRow>(e =>
        {
            e.ToTable("Groups");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Code);
        });

        modelBuilder.Entity<GroupMemberRow>(e =>
        {
            e.ToTable("GroupMembers");
            e.HasKey(x => new { x.GroupId, x.UserId });
            e.HasOne<GroupRow>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<UserRow>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // Posts
        modelBuilder.Entity<PostRow>(e =>
        {
            e.ToTable("Posts");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.AuthorId);
            e.HasIndex(x => x.CourseCode);
            e.HasIndex(x => x.GroupId);
            e.HasIndex(x => x.CreatedAt);
            e.HasOne<UserRow>().WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Cascade);
        });

        // Post Reactions (composite PK: one active reaction per user per post)
        modelBuilder.Entity<PostReactionRow>(e =>
        {
            e.ToTable("PostReactions");
            e.HasKey(x => new { x.PostId, x.UserId });
            e.HasOne<PostRow>().WithMany().HasForeignKey(x => x.PostId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<UserRow>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // Comments (self-referencing replies via ParentCommentId)
        modelBuilder.Entity<CommentRow>(e =>
        {
            e.ToTable("Comments");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.PostId);
            e.HasIndex(x => x.AuthorId);
            e.HasIndex(x => x.ParentCommentId);
            e.HasOne<PostRow>().WithMany().HasForeignKey(x => x.PostId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<UserRow>().WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Cascade);
        });

        // Comment Reactions
        modelBuilder.Entity<CommentReactionRow>(e =>
        {
            e.ToTable("CommentReactions");
            e.HasKey(x => new { x.CommentId, x.UserId, x.ReactionType });
            e.HasOne<CommentRow>().WithMany().HasForeignKey(x => x.CommentId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<UserRow>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // Conversations & Participants & Messages
        modelBuilder.Entity<ConversationRow>(e =>
        {
            e.ToTable("Conversations");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.LastMessageTimestamp);
        });

        modelBuilder.Entity<ConversationParticipantRow>(e =>
        {
            e.ToTable("ConversationParticipants");
            e.HasKey(x => new { x.ConversationId, x.UserId });
            e.HasOne<ConversationRow>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<UserRow>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MessageRow>(e =>
        {
            e.ToTable("Messages");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.ConversationId);
            e.HasIndex(x => x.Timestamp);
            e.HasOne<ConversationRow>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<UserRow>().WithMany().HasForeignKey(x => x.SenderId).OnDelete(DeleteBehavior.Cascade);
        });

        // Marketplace, Ads, Orders
        modelBuilder.Entity<MarketplaceItemRow>(e =>
        {
            e.ToTable("MarketplaceItems");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.SellerId);
            e.HasIndex(x => x.Category);
            e.HasIndex(x => x.Status);
        });

        modelBuilder.Entity<AdCampaignRow>(e =>
        {
            e.ToTable("AdCampaigns");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Status);
        });

        modelBuilder.Entity<OrderRow>(e =>
        {
            e.ToTable("Orders");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.TransactionId).IsUnique();
            e.HasIndex(x => x.UserId);
        });

        // Notifications, Opportunities
        modelBuilder.Entity<NotificationRow>(e =>
        {
            e.ToTable("Notifications");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => x.IsRead);
        });

        modelBuilder.Entity<OpportunityRow>(e =>
        {
            e.ToTable("Opportunities");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Type);
        });

        // Sessions & Security Audit Logs
        modelBuilder.Entity<SessionRow>(e =>
        {
            e.ToTable("Sessions");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => x.RefreshTokenHash);
            e.HasOne<UserRow>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AuditLogRow>(e =>
        {
            e.ToTable("AuditLogs");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => x.CreatedAt);
        });

        // Content Moderation Reports & Uploaded Files
        modelBuilder.Entity<ContentReportRow>(e =>
        {
            e.ToTable("ContentReports");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.TargetId);
        });

        modelBuilder.Entity<UploadedFileRow>(e =>
        {
            e.ToTable("UploadedFiles");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.UploaderId);
            e.HasIndex(x => x.CreatedAt);
        });

        // Migration Ledger
        modelBuilder.Entity<SchemaMigrationRow>(e =>
        {
            e.ToTable("SchemaMigrations");
            e.HasKey(x => x.MigrationId);
        });
    }
}

public sealed class UserRow
{
    [Key] public string Id { get; set; } = string.Empty;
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
    public string Location { get; set; } = string.Empty;
    public string SkillsJson { get; set; } = "[]";
    public string CoursesJson { get; set; } = "[]";
    public string SavedPostIdsJson { get; set; } = "[]";
    public string SkillEndorsementsJson { get; set; } = "{}";
    public bool OpenToOpportunities { get; set; } = true;
    public string Role { get; set; } = "Student";
    public bool IsVerifiedScholar { get; set; }
    public bool EmailVerified { get; set; }
    public string? EmailVerificationCodeHash { get; set; }
    public string? EmailVerificationExpiresUtc { get; set; }
    public string? PasswordResetTokenHash { get; set; }
    public string? PasswordResetExpiresUtc { get; set; }
    public bool TwoFactorEnabled { get; set; }
    public string? TwoFactorSecret { get; set; }
    public string? PendingTwoFactorSecret { get; set; }
    public string RecoveryCodesJson { get; set; } = "[]";
    public int FailedLoginAttempts { get; set; }
    public string? LockoutEndUtc { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
}

public sealed class FriendshipRow
{
    public string UserId { get; set; } = string.Empty;
    public string FriendId { get; set; } = string.Empty;
}

public sealed class FriendRequestRow
{
    [Key] public string Id { get; set; } = string.Empty;
    public string SenderId { get; set; } = string.Empty;
    public string ReceiverId { get; set; } = string.Empty;
    public string Status { get; set; } = "pending";
    public string CreatedAt { get; set; } = string.Empty;
}

public sealed class GroupRow
{
    [Key] public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Category { get; set; } = "Academic";
    public string Description { get; set; } = string.Empty;
    public string Banner { get; set; } = string.Empty;
    public int PostCount { get; set; }
    public string CreatorId { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
}

public sealed class GroupMemberRow
{
    public string GroupId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
}

public sealed class PostRow
{
    [Key] public string Id { get; set; } = string.Empty;
    public string AuthorId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string CourseCode { get; set; } = "GEN101";
    public string TagsJson { get; set; } = "[]";
    public string Content { get; set; } = string.Empty;
    public string Media { get; set; } = string.Empty;
    public string? CodeSnippet { get; set; }
    public int CommentsCount { get; set; }
    public int SharesCount { get; set; }
    public string? GroupId { get; set; }
    public string? OriginalPostId { get; set; }
    public string? OriginalPostJson { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
}

public sealed class PostReactionRow
{
    public string PostId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string ReactionType { get; set; } = "like";
}

public sealed class CommentRow
{
    [Key] public string Id { get; set; } = string.Empty;
    public string PostId { get; set; } = string.Empty;
    public string AuthorId { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public string? ParentCommentId { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
    public string? UpdatedAt { get; set; }
}

public sealed class CommentReactionRow
{
    public string CommentId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string ReactionType { get; set; } = "like";
}

public sealed class ConversationRow
{
    [Key] public string Id { get; set; } = string.Empty;
    public string Type { get; set; } = "direct";
    public string Name { get; set; } = string.Empty;
    public string LastMessage { get; set; } = string.Empty;
    public string LastMessageSnippet { get; set; } = string.Empty;
    public string LastMessageTimestamp { get; set; } = string.Empty;
    public int UnreadCount { get; set; }
}

public sealed class ConversationParticipantRow
{
    public string ConversationId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public int UnreadCount { get; set; }
}

public sealed class MessageRow
{
    [Key] public string Id { get; set; } = string.Empty;
    public string ConversationId { get; set; } = string.Empty;
    public string SenderId { get; set; } = string.Empty;
    public string Text { get; set; } = string.Empty;
    public string ReadByJson { get; set; } = "[]";
    public string Timestamp { get; set; } = string.Empty;
}

public sealed class MarketplaceItemRow
{
    [Key] public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Category { get; set; } = "Textbooks";
    public double Price { get; set; }
    public string Condition { get; set; } = "Good";
    public string CourseCode { get; set; } = "GEN101";
    public string SellerId { get; set; } = string.Empty;
    public string SellerName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Image { get; set; } = string.Empty;
    public string Status { get; set; } = "available";
    public bool IsSold { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
}

public sealed class AdCampaignRow
{
    [Key] public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string SponsorName { get; set; } = string.Empty;
    public string Tagline { get; set; } = string.Empty;
    public string TargetAudience { get; set; } = "All Students";
    public string Placement { get; set; } = "feed";
    public double BudgetTotal { get; set; }
    public double BudgetSpent { get; set; }
    public int Clicks { get; set; }
    public int Impressions { get; set; }
    public string Status { get; set; } = "active";
    public string CtaText { get; set; } = "Learn More";
    public string CtaLink { get; set; } = "#";
    public string Badge { get; set; } = "Sponsored";
    public string Image { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
}

public sealed class OrderRow
{
    [Key] public string Id { get; set; } = string.Empty;
    public string TransactionId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string? ItemId { get; set; }
    public string ItemIdsJson { get; set; } = "[]";
    public string? AdId { get; set; }
    public string ItemTitle { get; set; } = string.Empty;
    public double Amount { get; set; }
    public string PaymentMethod { get; set; } = string.Empty;
    public string DeliveryType { get; set; } = string.Empty;
    public string Status { get; set; } = "Completed";
    public string CreatedAt { get; set; } = string.Empty;
}

public sealed class NotificationRow
{
    [Key] public string Id { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string ActorId { get; set; } = string.Empty;
    public string ActorName { get; set; } = string.Empty;
    public string Type { get; set; } = "system";
    public string Message { get; set; } = string.Empty;
    public string Link { get; set; } = "#";
    public bool IsRead { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
}

public sealed class OpportunityRow
{
    [Key] public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Organization { get; set; } = string.Empty;
    public string Type { get; set; } = "Internship";
    public string Location { get; set; } = string.Empty;
    public string Stipend { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Deadline { get; set; } = string.Empty;
    public string RequiredSkillsJson { get; set; } = "[]";
    public string PostedById { get; set; } = string.Empty;
    public string PostedByName { get; set; } = string.Empty;
    public string ApplicantIdsJson { get; set; } = "[]";
    public string CreatedAt { get; set; } = string.Empty;
}

public sealed class SessionRow
{
    [Key] public string Id { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string RefreshTokenHash { get; set; } = string.Empty;
    public string UserAgent { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
    public bool IsRevoked { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
    public string LastUsedAt { get; set; } = string.Empty;
    public string ExpiresAt { get; set; } = string.Empty;
}

public sealed class AuditLogRow
{
    [Key] public string Id { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
    public string UserAgent { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
}

public sealed class ContentReportRow
{
    [Key] public string Id { get; set; } = string.Empty;
    public string TargetType { get; set; } = "post";
    public string TargetId { get; set; } = string.Empty;
    public string? PostId { get; set; }
    public string TargetPreview { get; set; } = string.Empty;
    public string ReporterId { get; set; } = string.Empty;
    public string ReporterName { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string Status { get; set; } = "pending";
    public string? ResolvedById { get; set; }
    public string? ResolutionNote { get; set; }
    public string CreatedAt { get; set; } = string.Empty;
    public string? ResolvedAt { get; set; }
}

public sealed class UploadedFileRow
{
    [Key] public string Id { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public string StoredFileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string UploaderId { get; set; } = string.Empty;
    public string Category { get; set; } = "post";
    public string Url { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
}

public sealed class SchemaMigrationRow
{
    [Key] public string MigrationId { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string AppliedAt { get; set; } = string.Empty;
}
