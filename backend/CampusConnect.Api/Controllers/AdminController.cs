using CampusConnect.Api.Data;
using CampusConnect.Api.Models;
using CampusConnect.Api.Security;
using CampusConnect.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace CampusConnect.Api.Controllers;

[ApiController]
[Route("api")]
public sealed class AdminController : ControllerBase
{
    private static readonly HashSet<string> AllowedRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Student", "Faculty", "Admin"
    };

    private readonly JsonDataStore _store;
    private readonly RealtimeEventBus _events;

    public AdminController(JsonDataStore store, RealtimeEventBus events)
    {
        _store = store;
        _events = events;
    }

    private static bool IsAdmin(UserEntity? u) =>
        u is not null && string.Equals(u.Role, "Admin", StringComparison.OrdinalIgnoreCase);

    private static bool IsModerator(UserEntity? u) =>
        u is not null && (
            string.Equals(u.Role, "Admin", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(u.Role, "Faculty", StringComparison.OrdinalIgnoreCase));

    [HttpPost("reports")]
    public async Task<IActionResult> CreateReport([FromBody] CreateReportRequest request)
    {
        var targetType = request.TargetType?.Trim().ToLowerInvariant();
        if (targetType != "post" && targetType != "comment")
            return BadRequest(new { message = "TargetType must be 'post' or 'comment'." });

        if (string.IsNullOrWhiteSpace(request.TargetId) || string.IsNullOrWhiteSpace(request.Reason))
            return BadRequest(new { message = "TargetId and Reason are required." });

        var actorId = HttpContext.ResolveActorUserId();
        var cleanReason = InputSanitizer.ClampText(request.Reason, 400);
        var ip = HttpContext.ResolveClientIp();
        var ua = InputSanitizer.ClampText(Request.Headers.UserAgent.FirstOrDefault(), 180, "Web Client");

        var outcome = await _store.MutateAsync<(int Status, string? Error, ContentReportEntity? Report, List<string> ModIds)>(db =>
        {
            string? resolvedPostId = request.PostId;
            string preview;

            if (targetType == "post")
            {
                var post = db.Posts.FirstOrDefault(p => p.Id == request.TargetId.Trim());
                if (post is null) return (StatusCodes.Status404NotFound, "Target post not found.", null, new());
                resolvedPostId = post.Id;
                preview = InputSanitizer.ClampText($"{post.Title}: {post.Content}", 160);
            }
            else
            {
                var comment = db.Comments.FirstOrDefault(c => c.Id == request.TargetId.Trim());
                if (comment is null) return (StatusCodes.Status404NotFound, "Target comment not found.", null, new());
                resolvedPostId = comment.PostId;
                preview = InputSanitizer.ClampText(comment.Text, 160);
            }

            var reporter = db.Users.FirstOrDefault(u => u.Id == actorId);
            var report = new ContentReportEntity
            {
                Id = $"rep_{Guid.NewGuid().ToString("N")[..8]}",
                TargetType = targetType,
                TargetId = request.TargetId.Trim(),
                PostId = resolvedPostId,
                TargetPreview = preview,
                ReporterId = actorId,
                ReporterName = reporter?.Name ?? "Campus Member",
                Reason = cleanReason,
                Status = "pending",
                CreatedAt = DateTime.UtcNow.ToString("O")
            };

            db.Reports.Insert(0, report);
            JsonDataStore.AddAuditLogUnsafe(db, actorId, "content_reported", $"Reported {targetType} {report.TargetId}: {cleanReason}", ip, ua);

            var modIds = db.Users
                .Where(IsModerator)
                .Select(u => u.Id)
                .ToList();

            return (StatusCodes.Status201Created, null, report.Clone(), modIds);
        });

        if (outcome.Status != StatusCodes.Status201Created)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        if (outcome.Report is not null && outcome.ModIds.Count > 0)
        {
            _events.BroadcastToUsers("report:created", outcome.Report, outcome.ModIds);
        }

        return StatusCode(StatusCodes.Status201Created, outcome.Report);
    }

    [HttpGet("admin/analytics")]
    public async Task<IActionResult> GetAnalytics()
    {
        var actor = await HttpContext.ResolveActorUserAsync(_store);
        if (!IsModerator(actor))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Admin or Faculty role is required." });

        var data = await _store.ReadAsync(db =>
        {
            var topCourses = db.Posts
                .GroupBy(p => p.CourseCode)
                .Select(g => new { courseCode = g.Key, count = g.Count() })
                .OrderByDescending(x => x.count)
                .Take(6)
                .ToList();

            return new
            {
                totalUsers = db.Users.Count,
                roleBreakdown = new
                {
                    admin = db.Users.Count(u => string.Equals(u.Role, "Admin", StringComparison.OrdinalIgnoreCase)),
                    faculty = db.Users.Count(u => string.Equals(u.Role, "Faculty", StringComparison.OrdinalIgnoreCase)),
                    student = db.Users.Count(u => string.Equals(u.Role, "Student", StringComparison.OrdinalIgnoreCase))
                },
                verifiedScholars = db.Users.Count(u => u.IsVerifiedScholar),
                emailVerifiedUsers = db.Users.Count(u => u.EmailVerified),
                twoFactorEnabledUsers = db.Users.Count(u => u.TwoFactorEnabled),
                totalPosts = db.Posts.Count,
                totalComments = db.Comments.Count,
                totalGroups = db.Groups.Count,
                totalMessages = db.Messages.Count,
                totalUploads = db.UploadedFiles.Count,
                pendingReports = db.Reports.Count(r => string.Equals(r.Status, "pending", StringComparison.OrdinalIgnoreCase)),
                totalOrders = db.Orders.Count,
                orderVolumeUsd = Math.Round(db.Orders.Sum(o => o.Amount), 2),
                activeSseConnections = _events.ConnectedCount,
                activeSessions = db.Sessions.Count(s => !s.IsRevoked),
                topCourses,
                database = new
                {
                    engine = "SQLite (EF Core 10)",
                    walMode = true,
                    sizeBytes = _store.GetDatabaseSizeBytes(),
                    migrations = _store.AppliedMigrations
                }
            };
        });

        return Ok(data);
    }

    [HttpGet("admin/reports")]
    public async Task<IActionResult> ListReports([FromQuery] string? status = null)
    {
        var actor = await HttpContext.ResolveActorUserAsync(_store);
        if (!IsModerator(actor))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Admin or Faculty role is required." });

        var reports = await _store.ReadAsync(db =>
        {
            IEnumerable<ContentReportEntity> query = db.Reports;
            if (!string.IsNullOrWhiteSpace(status) && !string.Equals(status, "all", StringComparison.OrdinalIgnoreCase))
            {
                var st = status.Trim();
                query = query.Where(r => string.Equals(r.Status, st, StringComparison.OrdinalIgnoreCase));
            }
            return query.OrderByDescending(r => r.CreatedAt).Select(r => r.Clone()).ToList();
        });

        return Ok(reports);
    }

    [HttpPost("admin/reports/{id}/resolve")]
    public async Task<IActionResult> ResolveReport(string id, [FromBody] ResolveReportRequest request)
    {
        var actor = await HttpContext.ResolveActorUserAsync(_store);
        if (!IsModerator(actor))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Admin or Faculty role is required." });

        var action = request.Action?.Trim().ToLowerInvariant();
        if (action != "dismiss" && action != "remove_content")
            return BadRequest(new { message = "Action must be 'dismiss' or 'remove_content'." });

        var note = InputSanitizer.ClampText(request.Note, 300, action == "remove_content" ? "Removed by moderator." : "Dismissed after review.");
        var ip = HttpContext.ResolveClientIp();
        var ua = InputSanitizer.ClampText(Request.Headers.UserAgent.FirstOrDefault(), 180, "Web Client");

        var outcome = await _store.MutateAsync<(int Status, string? Error, ContentReportEntity? Report, string? DeletedPostId, string? DeletedCommentId, string? CommentPostId, List<string> RemovedCommentIds, int NewCommentsCount)>(db =>
        {
            var report = db.Reports.FirstOrDefault(r => r.Id == id);
            if (report is null) return (StatusCodes.Status404NotFound, "Report not found.", null, null, null, null, new(), 0);

            string? delPostId = null;
            string? delCommentId = null;
            string? commentPostId = null;
            var removedCommentIds = new List<string>();
            var newCommentsCount = 0;

            if (action == "remove_content")
            {
                if (report.TargetType == "post")
                {
                    var post = db.Posts.FirstOrDefault(p => p.Id == report.TargetId);
                    if (post is not null)
                    {
                        if (!string.IsNullOrWhiteSpace(post.GroupId))
                        {
                            var grp = db.Groups.FirstOrDefault(g => g.Id == post.GroupId);
                            if (grp is not null) grp.PostCount = Math.Max(0, grp.PostCount - 1);
                        }
                        db.Posts.Remove(post);
                        db.Comments.RemoveAll(c => c.PostId == post.Id);
                        delPostId = post.Id;
                    }
                }
                else
                {
                    var comment = db.Comments.FirstOrDefault(c => c.Id == report.TargetId);
                    if (comment is not null)
                    {
                        commentPostId = comment.PostId;
                        delCommentId = comment.Id;
                        var toRemove = new HashSet<string> { comment.Id };
                        var added = true;
                        while (added)
                        {
                            added = false;
                            foreach (var c in db.Comments.Where(c => c.PostId == comment.PostId))
                            {
                                var parent = c.ParentCommentId ?? c.ParentId;
                                if (parent is not null && toRemove.Contains(parent) && toRemove.Add(c.Id))
                                    added = true;
                            }
                        }
                        removedCommentIds = toRemove.ToList();
                        db.Comments.RemoveAll(c => c.PostId == comment.PostId && toRemove.Contains(c.Id));
                        var post = db.Posts.FirstOrDefault(p => p.Id == comment.PostId);
                        if (post is not null)
                        {
                            post.Comments.RemoveAll(c => toRemove.Contains(c.Id));
                            post.CommentsCount = post.Comments.Count;
                            newCommentsCount = post.CommentsCount;
                        }
                    }
                }
                report.Status = "resolved";
            }
            else
            {
                report.Status = "dismissed";
            }

            report.ResolvedById = actor!.Id;
            report.ResolutionNote = note;
            report.ResolvedAt = DateTime.UtcNow.ToString("O");

            JsonDataStore.AddAuditLogUnsafe(db, actor.Id, "moderation_resolved", $"Report {report.Id} ({action}): {note}", ip, ua);
            return (StatusCodes.Status200OK, null, report.Clone(), delPostId, delCommentId, commentPostId, removedCommentIds, newCommentsCount);
        });

        if (outcome.Status != StatusCodes.Status200OK)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        if (!string.IsNullOrWhiteSpace(outcome.DeletedPostId))
            _events.Broadcast("post:deleted", new { postId = outcome.DeletedPostId });
        if (!string.IsNullOrWhiteSpace(outcome.DeletedCommentId) && !string.IsNullOrWhiteSpace(outcome.CommentPostId))
            _events.Broadcast("comment:deleted", new { postId = outcome.CommentPostId, commentId = outcome.DeletedCommentId, removedIds = outcome.RemovedCommentIds, commentsCount = outcome.NewCommentsCount });

        return Ok(outcome.Report);
    }

    [HttpPatch("admin/users/{id}/role")]
    public async Task<IActionResult> UpdateUserRole(string id, [FromBody] UpdateUserRoleRequest request)
    {
        var actor = await HttpContext.ResolveActorUserAsync(_store);
        if (!IsAdmin(actor))
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Admin role is required to modify user roles." });

        string? normalizedRole = null;
        if (!string.IsNullOrWhiteSpace(request.Role))
        {
            var r = request.Role.Trim();
            if (!AllowedRoles.Contains(r))
                return BadRequest(new { message = "Role must be 'Student', 'Faculty', or 'Admin'." });
            normalizedRole = AllowedRoles.First(x => x.Equals(r, StringComparison.OrdinalIgnoreCase));
        }

        var ip = HttpContext.ResolveClientIp();
        var ua = InputSanitizer.ClampText(Request.Headers.UserAgent.FirstOrDefault(), 180, "Web Client");

        var updated = await _store.MutateAsync<UserDto?>(db =>
        {
            var user = db.Users.FirstOrDefault(u => u.Id == id);
            if (user is null) return null;

            if (normalizedRole is not null) user.Role = normalizedRole;
            if (request.IsVerifiedScholar.HasValue) user.IsVerifiedScholar = request.IsVerifiedScholar.Value;

            JsonDataStore.AddAuditLogUnsafe(
                db,
                actor!.Id,
                "role_updated",
                $"Updated {user.Email} -> role={user.Role}, verified={user.IsVerifiedScholar}.",
                ip,
                ua);

            return UserDto.FromEntity(user);
        });

        if (updated is null) return NotFound(new { message = $"User '{id}' not found." });

        _events.Broadcast("user:updated", updated);
        return Ok(updated);
    }
}
