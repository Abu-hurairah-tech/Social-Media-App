using CampusConnect.Api.Data;
using CampusConnect.Api.Models;
using CampusConnect.Api.Security;
using CampusConnect.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace CampusConnect.Api.Controllers;

[ApiController]
[Route("api/posts")]
public sealed class PostsController : ControllerBase
{
    private static readonly HashSet<string> AllowedReactions = new(StringComparer.OrdinalIgnoreCase)
    {
        "like", "heart", "celebrate", "idea", "thinking"
    };

    private readonly JsonDataStore _store;
    private readonly RealtimeEventBus _events;

    public PostsController(JsonDataStore store, RealtimeEventBus events)
    {
        _store = store;
        _events = events;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? userId,
        [FromQuery] string? category,
        [FromQuery] string? groupId,
        [FromQuery] int? page,
        [FromQuery] int? limit)
    {
        if (page.HasValue)
        {
            var safePage = Math.Max(1, page.Value);
            var safeLimit = Math.Clamp(limit ?? 10, 1, 50);
            var (items, totalCount) = await _store.QueryPostsPagedAsync(safePage, safeLimit, userId, category, groupId);
            var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)safeLimit));
            return Ok(new
            {
                items,
                page = safePage,
                limit = safeLimit,
                totalCount,
                totalPages,
                hasMore = safePage < totalPages
            });
        }

        var posts = await _store.ReadAsync(db =>
        {
            IEnumerable<PostEntity> query = db.Posts;

            if (!string.IsNullOrWhiteSpace(userId))
                query = query.Where(p => p.AuthorId == userId);

            if (!string.IsNullOrWhiteSpace(groupId))
                query = query.Where(p => p.GroupId == groupId);

            if (!string.IsNullOrWhiteSpace(category))
            {
                var cat = category.Trim().ToLowerInvariant();
                query = query.Where(p =>
                    p.CourseCode.ToLowerInvariant().Contains(cat) ||
                    p.Tags.Any(t => t.ToLowerInvariant().Contains(cat)));
            }

            return query.OrderByDescending(p => p.CreatedAt).Select(p => p.Clone()).ToList();
        });

        return Ok(posts);
    }

    [HttpGet("saved")]
    public async Task<IActionResult> GetSaved()
    {
        var userId = HttpContext.ResolveActorUserId();
        var savedPosts = await _store.ReadAsync(db =>
        {
            var user = db.Users.FirstOrDefault(u => u.Id == userId);
            if (user?.SavedPostIds is null || user.SavedPostIds.Count == 0)
                return new List<PostEntity>();

            var set = new HashSet<string>(user.SavedPostIds, StringComparer.Ordinal);
            return db.Posts
                .Where(p => set.Contains(p.Id))
                .OrderByDescending(p => p.CreatedAt)
                .Select(p => p.Clone())
                .ToList();
        });

        return Ok(savedPosts);
    }

    [HttpPost("{id}/bookmark")]
    public async Task<IActionResult> ToggleBookmark(string id)
    {
        var userId = HttpContext.ResolveActorUserId();
        var outcome = await _store.MutateAsync<(string Status, bool Saved, List<string> SavedPostIds)>(db =>
        {
            var postExists = db.Posts.Any(p => p.Id == id);
            if (!postExists) return ("post_not_found", false, new List<string>());

            var user = db.Users.FirstOrDefault(u => u.Id == userId);
            if (user is null) return ("user_not_found", false, new List<string>());

            user.SavedPostIds ??= new();
            bool saved;
            if (user.SavedPostIds.Contains(id, StringComparer.Ordinal))
            {
                user.SavedPostIds.Remove(id);
                saved = false;
            }
            else
            {
                user.SavedPostIds.Insert(0, id);
                saved = true;
            }

            return ("ok", saved, new List<string>(user.SavedPostIds));
        });

        if (outcome.Status == "post_not_found") return NotFound(new { message = $"Post '{id}' not found." });
        if (outcome.Status == "user_not_found") return NotFound(new { message = "User not found." });
        return Ok(new { success = true, postId = id, saved = outcome.Saved, savedPostIds = outcome.SavedPostIds });
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(string id)
    {
        var post = await _store.ReadAsync(db => db.Posts.FirstOrDefault(p => p.Id == id)?.Clone());
        if (post is null) return NotFound(new { message = $"Post '{id}' not found." });
        return Ok(post);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreatePostRequest request)
    {
        if (HttpContext.IsSpoofingAttempt(request.AuthorId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Cannot create a post on behalf of another user." });
        }

        var hasContent = !string.IsNullOrWhiteSpace(request.Content)
                         || !string.IsNullOrWhiteSpace(request.Title)
                         || !string.IsNullOrWhiteSpace(request.Media)
                         || !string.IsNullOrWhiteSpace(request.CodeSnippet);
        if (!hasContent)
        {
            return BadRequest(new { message = "Post must include title, content, media, or a code snippet." });
        }

        var authorId = HttpContext.ResolveActorUserId(request.AuthorId);
        var created = await _store.MutateAsync<PostEntity>(db =>
        {
            var id = !string.IsNullOrWhiteSpace(request.Id) && !db.Posts.Any(p => p.Id == request.Id.Trim())
                ? InputSanitizer.ClampText(request.Id, 64)
                : $"p_{Guid.NewGuid().ToString("N")[..10]}";

            var safeTags = InputSanitizer.SanitizeStringList(request.Tags, maxItems: 15, maxItemLen: 40);
            if (safeTags.Count == 0) safeTags = new List<string> { "#Coursework", "#Academic" };

            var post = new PostEntity
            {
                Id = id,
                AuthorId = authorId,
                Title = InputSanitizer.ClampText(request.Title, 200, "Coursework Update"),
                CourseCode = InputSanitizer.ClampText(request.CourseCode, 24, "CS501"),
                Tags = safeTags,
                Content = InputSanitizer.ClampText(request.Content, 15_000),
                Media = string.IsNullOrWhiteSpace(request.Media) ? string.Empty : InputSanitizer.SanitizeSafeUrlOrPath(request.Media, string.Empty),
                CodeSnippet = request.CodeSnippet is null ? null : InputSanitizer.ClampText(request.CodeSnippet, 20_000),
                Reactions = PostEntity.CreateEmptyReactions(),
                CommentsCount = 0,
                SharesCount = 0,
                GroupId = string.IsNullOrWhiteSpace(request.GroupId) ? null : request.GroupId.Trim(),
                OriginalPostId = request.OriginalPostId,
                OriginalPost = request.OriginalPost?.Clone(),
                Comments = new List<CommentEntity>(),
                CreatedAt = DateTime.UtcNow.ToString("O")
            };

            db.Posts.Insert(0, post);

            if (!string.IsNullOrWhiteSpace(post.GroupId))
            {
                var group = db.Groups.FirstOrDefault(g => g.Id == post.GroupId);
                if (group is not null) group.PostCount++;
            }

            return post.Clone();
        });

        _events.Broadcast("post:created", created);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Update(string id, [FromBody] UpdatePostRequest request)
    {
        var outcome = await _store.MutateAsync<(int Status, string? Error, PostEntity? Post)>(db =>
        {
            var post = db.Posts.FirstOrDefault(p => p.Id == id);
            if (post is null) return (StatusCodes.Status404NotFound, $"Post '{id}' not found.", null);
            if (!HttpContext.IsOwnerOrDemo(post.AuthorId))
                return (StatusCodes.Status403Forbidden, "You can only edit your own posts.", null);

            if (request.Title is not null) post.Title = InputSanitizer.ClampText(request.Title, 200, post.Title);
            if (request.CourseCode is not null) post.CourseCode = InputSanitizer.ClampText(request.CourseCode, 24, post.CourseCode);
            if (request.Tags is not null) post.Tags = InputSanitizer.SanitizeStringList(request.Tags, maxItems: 15, maxItemLen: 40);
            if (request.Content is not null) post.Content = InputSanitizer.ClampText(request.Content, 15_000);
            if (request.Media is not null)
                post.Media = string.IsNullOrWhiteSpace(request.Media) ? string.Empty : InputSanitizer.SanitizeSafeUrlOrPath(request.Media, string.Empty);
            if (request.CodeSnippet is not null)
                post.CodeSnippet = string.IsNullOrWhiteSpace(request.CodeSnippet) ? null : InputSanitizer.ClampText(request.CodeSnippet, 20_000);

            return (StatusCodes.Status200OK, null, post.Clone());
        });

        if (outcome.Status != StatusCodes.Status200OK)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        if (outcome.Post is not null)
            _events.Broadcast("post:updated", outcome.Post);

        return Ok(outcome.Post);
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(string id)
    {
        var outcome = await _store.MutateAsync<(int Status, string? Error)>(db =>
        {
            var post = db.Posts.FirstOrDefault(p => p.Id == id);
            if (post is null) return (StatusCodes.Status404NotFound, $"Post '{id}' not found.");
            if (!HttpContext.IsOwnerOrDemo(post.AuthorId))
                return (StatusCodes.Status403Forbidden, "You can only delete your own posts.");

            if (!string.IsNullOrWhiteSpace(post.GroupId))
            {
                var group = db.Groups.FirstOrDefault(g => g.Id == post.GroupId);
                if (group is not null) group.PostCount = Math.Max(0, group.PostCount - 1);
            }

            db.Posts.Remove(post);
            db.Comments.RemoveAll(c => c.PostId == id);
            return (StatusCodes.Status200OK, null);
        });

        if (outcome.Status != StatusCodes.Status200OK)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        _events.Broadcast("post:deleted", new { postId = id });
        return Ok(new { deleted = true, postId = id });
    }

    [HttpPost("{id}/reactions")]
    public async Task<IActionResult> ToggleReaction(string id, [FromBody] ToggleReactionRequest? request)
    {
        if (HttpContext.IsSpoofingAttempt(request?.UserId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Cannot react on behalf of another user." });
        }

        var reactionType = string.IsNullOrWhiteSpace(request?.ReactionType) ? "like" : request.ReactionType.Trim().ToLowerInvariant();
        if (!AllowedReactions.Contains(reactionType)) reactionType = "like";

        var userId = HttpContext.ResolveActorUserId(request?.UserId);

        var reactOutcome = await _store.MutateAsync<(PostEntity? Post, NotificationEntity? Notification)>(db =>
        {
            var post = db.Posts.FirstOrDefault(p => p.Id == id);
            if (post is null) return (null, null);

            post.Reactions ??= PostEntity.CreateEmptyReactions();
            foreach (var key in AllowedReactions)
            {
                if (!post.Reactions.ContainsKey(key))
                    post.Reactions[key] = new List<string>();
            }

            NotificationEntity? notif = null;
            var list = post.Reactions[reactionType];
            if (list.Contains(userId))
            {
                list.Remove(userId);
            }
            else
            {
                foreach (var kv in post.Reactions)
                    kv.Value.Remove(userId);
                list.Add(userId);

                var actor = db.Users.FirstOrDefault(u => u.Id == userId);
                notif = JsonDataStore.AddNotificationUnsafe(
                    db,
                    post.AuthorId,
                    userId,
                    actor?.Name ?? "A peer",
                    "reaction",
                    $"reacted ({reactionType}) to your post: {post.Title}.",
                    "index.html");
            }

            return (post.Clone(), notif);
        });

        if (reactOutcome.Post is null) return NotFound(new { message = $"Post '{id}' not found." });

        _events.Broadcast("post:reacted", new { postId = id, reactions = reactOutcome.Post.Reactions, actorId = userId, reactionType });
        if (reactOutcome.Notification is not null)
            _events.Broadcast("notification:created", reactOutcome.Notification, reactOutcome.Notification.UserId);

        return Ok(reactOutcome.Post);
    }

    [HttpGet("{id}/comments")]
    public async Task<IActionResult> GetComments(string id)
    {
        var result = await _store.ReadAsync<(bool Exists, List<CommentEntity> Comments)>(db =>
        {
            var exists = db.Posts.Any(p => p.Id == id);
            var list = db.Comments
                .Where(c => c.PostId == id)
                .OrderBy(c => c.CreatedAt)
                .Select(c => c.Clone())
                .ToList();
            return (exists, list);
        });

        if (!result.Exists) return NotFound(new { message = $"Post '{id}' not found." });
        return Ok(result.Comments);
    }

    [HttpPost("{id}/comments")]
    public async Task<IActionResult> AddComment(string id, [FromBody] CreateCommentRequest request)
    {
        if (HttpContext.IsSpoofingAttempt(request.AuthorId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Cannot comment on behalf of another user." });
        }

        if (string.IsNullOrWhiteSpace(request.Text))
            return BadRequest(new { message = "Comment text cannot be empty." });

        var currentUserId = HttpContext.ResolveActorUserId(request.AuthorId);

        var outcome = await _store.MutateAsync<(int Status, string? Error, CommentEntity? Comment, int CommentsCount, NotificationEntity? Notification)>(db =>
        {
            var post = db.Posts.FirstOrDefault(p => p.Id == id);
            if (post is null) return (StatusCodes.Status404NotFound, $"Post '{id}' not found.", null, 0, null);

            var parentId = !string.IsNullOrWhiteSpace(request.ParentCommentId)
                ? request.ParentCommentId.Trim()
                : (!string.IsNullOrWhiteSpace(request.ParentId) ? request.ParentId.Trim() : null);

            if (parentId is not null && !db.Comments.Any(c => c.Id == parentId && c.PostId == id))
            {
                return (StatusCodes.Status400BadRequest, "Parent comment does not exist on this post.", null, 0, null);
            }

            var commentId = !string.IsNullOrWhiteSpace(request.Id) && !db.Comments.Any(c => c.Id == request.Id.Trim())
                ? InputSanitizer.ClampText(request.Id, 64)
                : $"c_{Guid.NewGuid().ToString("N")[..10]}";

            var comment = new CommentEntity
            {
                Id = commentId,
                PostId = id,
                AuthorId = currentUserId,
                Text = InputSanitizer.ClampText(request.Text, 4000),
                ParentCommentId = parentId,
                ParentId = parentId,
                Reactions = new() { ["like"] = new List<string>() },
                CreatedAt = DateTime.UtcNow.ToString("O")
            };

            db.Comments.Add(comment);
            post.Comments.Add(comment);
            post.CommentsCount = post.Comments.Count;

            var actor = db.Users.FirstOrDefault(u => u.Id == currentUserId);
            var notif = JsonDataStore.AddNotificationUnsafe(
                db,
                post.AuthorId,
                currentUserId,
                actor?.Name ?? "A peer",
                "comment",
                $"commented on your post: {post.Title}.",
                "index.html");

            return (StatusCodes.Status201Created, null, comment.Clone(), post.CommentsCount, notif);
        });

        if (outcome.Status != StatusCodes.Status201Created)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        _events.Broadcast("comment:created", new { postId = id, comment = outcome.Comment, commentsCount = outcome.CommentsCount });
        if (outcome.Notification is not null)
            _events.Broadcast("notification:created", outcome.Notification, outcome.Notification.UserId);

        return StatusCode(StatusCodes.Status201Created, outcome.Comment);
    }

    [HttpPost("{postId}/comments/{commentId}/reactions")]
    public async Task<IActionResult> ToggleCommentReaction(string postId, string commentId)
    {
        var userId = HttpContext.ResolveActorUserId();
        var updated = await _store.MutateAsync<CommentEntity?>(db =>
        {
            var comment = db.Comments.FirstOrDefault(c => c.Id == commentId && c.PostId == postId);
            if (comment is null) return null;

            comment.Reactions ??= new();
            if (!comment.Reactions.TryGetValue("like", out var likes) || likes is null)
            {
                likes = new List<string>();
                comment.Reactions["like"] = likes;
            }

            if (likes.Contains(userId)) likes.Remove(userId);
            else likes.Add(userId);

            var post = db.Posts.FirstOrDefault(p => p.Id == postId);
            var embedded = post?.Comments.FirstOrDefault(c => c.Id == commentId);
            if (embedded is not null)
            {
                embedded.Reactions = new Dictionary<string, List<string>> { ["like"] = new List<string>(likes) };
            }

            return comment.Clone();
        });

        if (updated is null) return NotFound(new { message = "Comment not found." });
        _events.Broadcast("comment:reacted", new { postId, commentId, reactions = updated.Reactions });
        return Ok(updated);
    }

    [HttpPut("{postId}/comments/{commentId}")]
    public async Task<IActionResult> UpdateComment(string postId, string commentId, [FromBody] UpdateCommentRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
            return BadRequest(new { message = "Comment text cannot be empty." });

        var actorId = HttpContext.ResolveActorUserId();
        var cleanText = InputSanitizer.ClampText(request.Text, 4000);

        var outcome = await _store.MutateAsync<(int Status, string? Error, CommentEntity? Comment)>(db =>
        {
            var comment = db.Comments.FirstOrDefault(c => c.Id == commentId && c.PostId == postId);
            if (comment is null) return (StatusCodes.Status404NotFound, "Comment not found.", null);

            if (!string.Equals(comment.AuthorId, actorId, StringComparison.Ordinal))
                return (StatusCodes.Status403Forbidden, "You can only edit your own comments.", null);

            var now = DateTime.UtcNow.ToString("O");
            comment.Text = cleanText;
            comment.UpdatedAt = now;

            var post = db.Posts.FirstOrDefault(p => p.Id == postId);
            var embedded = post?.Comments.FirstOrDefault(c => c.Id == commentId);
            if (embedded is not null)
            {
                embedded.Text = cleanText;
                embedded.UpdatedAt = now;
            }

            return (StatusCodes.Status200OK, null, comment.Clone());
        });

        if (outcome.Status != StatusCodes.Status200OK)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        _events.Broadcast("comment:updated", new
        {
            postId,
            commentId,
            text = outcome.Comment!.Text,
            updatedAt = outcome.Comment.UpdatedAt,
            comment = outcome.Comment
        });
        return Ok(outcome.Comment);
    }

    [HttpDelete("{postId}/comments/{commentId}")]
    public async Task<IActionResult> DeleteComment(string postId, string commentId)
    {
        var actorId = HttpContext.ResolveActorUserId();
        var outcome = await _store.MutateAsync<(int Status, string? Error, int RemovedCount, int CommentsCount, List<string> RemovedIds)>(db =>
        {
            var post = db.Posts.FirstOrDefault(p => p.Id == postId);
            if (post is null) return (StatusCodes.Status404NotFound, "Post not found.", 0, 0, new List<string>());

            var target = db.Comments.FirstOrDefault(c => c.Id == commentId && c.PostId == postId);
            if (target is null) return (StatusCodes.Status404NotFound, "Comment not found.", 0, 0, new List<string>());

            var actor = db.Users.FirstOrDefault(u => u.Id == actorId);
            var isMod = actor is not null && (
                string.Equals(actor.Role, "Admin", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(actor.Role, "Faculty", StringComparison.OrdinalIgnoreCase));

            if (!string.Equals(target.AuthorId, actorId, StringComparison.Ordinal) &&
                !string.Equals(post.AuthorId, actorId, StringComparison.Ordinal) &&
                !isMod)
            {
                return (StatusCodes.Status403Forbidden, "Only the comment author, post author, or a moderator can delete this comment.", 0, 0, new List<string>());
            }

            var toRemove = new HashSet<string> { commentId };
            var added = true;
            while (added)
            {
                added = false;
                foreach (var c in db.Comments.Where(c => c.PostId == postId))
                {
                    var parent = c.ParentCommentId ?? c.ParentId;
                    if (parent is not null && toRemove.Contains(parent) && toRemove.Add(c.Id))
                    {
                        added = true;
                    }
                }
            }

            db.Comments.RemoveAll(c => c.PostId == postId && toRemove.Contains(c.Id));
            post.Comments.RemoveAll(c => toRemove.Contains(c.Id));
            post.CommentsCount = post.Comments.Count;
            return (StatusCodes.Status200OK, null, toRemove.Count, post.CommentsCount, toRemove.ToList());
        });

        if (outcome.Status != StatusCodes.Status200OK)
            return StatusCode(outcome.Status, new { message = outcome.Error });

        _events.Broadcast("comment:deleted", new { postId, commentId, removedIds = outcome.RemovedIds, commentsCount = outcome.CommentsCount });
        return Ok(new { deleted = true, commentId, removedCount = outcome.RemovedCount });
    }

    [HttpPost("{id}/share")]
    public async Task<IActionResult> Share(string id, [FromBody] SharePostRequest? request)
    {
        request ??= new SharePostRequest();
        if (HttpContext.IsSpoofingAttempt(request.AuthorId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Cannot share on behalf of another user." });
        }

        var currentUserId = HttpContext.ResolveActorUserId(request.AuthorId);

        var result = await _store.MutateAsync<(PostEntity? Original, PostEntity? Shared, NotificationEntity? Notification)>(db =>
        {
            var post = db.Posts.FirstOrDefault(p => p.Id == id);
            if (post is null) return (null, null, null);

            post.SharesCount++;
            PostEntity? newPost = null;

            var isGroupShare = !string.IsNullOrWhiteSpace(request.GroupId) || string.Equals(request.Type, "group", StringComparison.OrdinalIgnoreCase);
            var isFeedShare = string.Equals(request.Type, "feed", StringComparison.OrdinalIgnoreCase)
                              || !string.IsNullOrWhiteSpace(request.Quote)
                              || !string.IsNullOrWhiteSpace(request.Thought)
                              || !string.IsNullOrWhiteSpace(request.Content)
                              || request.ToFeed == true;

            if (isGroupShare || isFeedShare)
            {
                var tags = new List<string>(post.Tags);
                var shareTag = isGroupShare ? "#GroupShare" : "#Shared";
                if (!tags.Contains(shareTag)) tags.Add(shareTag);

                var sharedId = !string.IsNullOrWhiteSpace(request.NewPostId) && !db.Posts.Any(p => p.Id == request.NewPostId.Trim())
                    ? InputSanitizer.ClampText(request.NewPostId, 64)
                    : $"p_{Guid.NewGuid().ToString("N")[..10]}";

                var contentText = request.Quote ?? request.Thought ?? request.Content
                                  ?? (isGroupShare ? $"Shared coursework from {post.CourseCode}" : string.Empty);

                newPost = new PostEntity
                {
                    Id = sharedId,
                    AuthorId = currentUserId,
                    GroupId = isGroupShare && !string.IsNullOrWhiteSpace(request.GroupId) ? request.GroupId.Trim() : null,
                    Title = InputSanitizer.ClampText(
                        request.Title,
                        200,
                        isGroupShare ? $"[Shared] {post.Title}" : $"Quote: {post.Title}"),
                    Content = InputSanitizer.ClampText(contentText, 15_000),
                    CourseCode = post.CourseCode,
                    Tags = tags,
                    CodeSnippet = post.CodeSnippet,
                    Reactions = PostEntity.CreateEmptyReactions(),
                    OriginalPostId = post.Id,
                    OriginalPost = new OriginalPostEmbed
                    {
                        Id = post.Id,
                        Title = post.Title,
                        AuthorId = post.AuthorId,
                        CourseCode = post.CourseCode,
                        Content = post.Content
                    },
                    CreatedAt = DateTime.UtcNow.ToString("O")
                };

                db.Posts.Insert(0, newPost);

                if (isGroupShare && !string.IsNullOrWhiteSpace(request.GroupId))
                {
                    var group = db.Groups.FirstOrDefault(g => g.Id == request.GroupId);
                    if (group is not null) group.PostCount++;
                }
            }

            var actor = db.Users.FirstOrDefault(u => u.Id == currentUserId);
            var notif = JsonDataStore.AddNotificationUnsafe(
                db,
                post.AuthorId,
                currentUserId,
                actor?.Name ?? "A peer",
                "share",
                $"reposted your showcase: {post.Title}.",
                "index.html");

            return (post.Clone(), newPost?.Clone(), notif);
        });

        if (result.Original is null) return NotFound(new { message = $"Post '{id}' not found." });

        _events.Broadcast("post:shared", new { postId = id, sharesCount = result.Original.SharesCount, newPost = result.Shared });
        if (result.Notification is not null)
            _events.Broadcast("notification:created", result.Notification, result.Notification.UserId);

        return Ok(new { post = result.Original, newPost = result.Shared });
    }
}
