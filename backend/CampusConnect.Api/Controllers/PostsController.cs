using CampusConnect.Api.Data;
using CampusConnect.Api.Models;
using CampusConnect.Api.Security;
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

    public PostsController(JsonDataStore store)
    {
        _store = store;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? userId, [FromQuery] string? category, [FromQuery] string? groupId)
    {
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

            return query.OrderByDescending(p => p.CreatedAt).ToList();
        });

        return Ok(posts);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(string id)
    {
        var post = await _store.ReadAsync(db => db.Posts.FirstOrDefault(p => p.Id == id));
        if (post is null) return NotFound(new { message = $"Post '{id}' not found." });
        return Ok(post);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreatePostRequest request)
    {
        var currentUserId = HttpContext.GetCurrentUserId();
        var created = await _store.MutateAsync<PostEntity>(db =>
        {
            var id = !string.IsNullOrWhiteSpace(request.Id) && !db.Posts.Any(p => p.Id == request.Id)
                ? request.Id.Trim()
                : $"p_{Guid.NewGuid().ToString("N")[..10]}";

            var post = new PostEntity
            {
                Id = id,
                AuthorId = !string.IsNullOrWhiteSpace(request.AuthorId) ? request.AuthorId.Trim() : currentUserId,
                Title = !string.IsNullOrWhiteSpace(request.Title) ? request.Title.Trim() : "Coursework Update",
                CourseCode = !string.IsNullOrWhiteSpace(request.CourseCode) ? request.CourseCode.Trim() : "CS501",
                Tags = request.Tags is { Count: > 0 } ? new List<string>(request.Tags) : new List<string> { "#Coursework", "#Academic" },
                Content = request.Content?.Trim() ?? string.Empty,
                Media = request.Media?.Trim() ?? string.Empty,
                CodeSnippet = request.CodeSnippet,
                Reactions = PostEntity.CreateEmptyReactions(),
                CommentsCount = 0,
                SharesCount = 0,
                GroupId = string.IsNullOrWhiteSpace(request.GroupId) ? null : request.GroupId.Trim(),
                OriginalPostId = request.OriginalPostId,
                OriginalPost = request.OriginalPost,
                Comments = new List<CommentEntity>(),
                CreatedAt = DateTime.UtcNow.ToString("O")
            };

            db.Posts.Insert(0, post);

            if (!string.IsNullOrWhiteSpace(post.GroupId))
            {
                var group = db.Groups.FirstOrDefault(g => g.Id == post.GroupId);
                if (group is not null) group.PostCount++;
            }

            return post;
        });

        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(string id)
    {
        var deleted = await _store.MutateAsync<bool>(db =>
        {
            var post = db.Posts.FirstOrDefault(p => p.Id == id);
            if (post is null) return false;

            db.Posts.Remove(post);
            db.Comments.RemoveAll(c => c.PostId == id);
            return true;
        });

        if (!deleted) return NotFound(new { message = $"Post '{id}' not found." });
        return Ok(new { deleted = true, postId = id });
    }

    [HttpPost("{id}/reactions")]
    public async Task<IActionResult> ToggleReaction(string id, [FromBody] ToggleReactionRequest? request)
    {
        var reactionType = string.IsNullOrWhiteSpace(request?.ReactionType) ? "like" : request.ReactionType.Trim().ToLowerInvariant();
        if (!AllowedReactions.Contains(reactionType)) reactionType = "like";

        var userId = !string.IsNullOrWhiteSpace(request?.UserId)
            ? request.UserId.Trim()
            : HttpContext.GetCurrentUserId();

        var updated = await _store.MutateAsync<PostEntity?>(db =>
        {
            var post = db.Posts.FirstOrDefault(p => p.Id == id);
            if (post is null) return null;

            post.Reactions ??= PostEntity.CreateEmptyReactions();
            foreach (var key in AllowedReactions)
            {
                if (!post.Reactions.ContainsKey(key))
                    post.Reactions[key] = new List<string>();
            }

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
            }

            return post;
        });

        if (updated is null) return NotFound(new { message = $"Post '{id}' not found." });
        return Ok(updated);
    }

    [HttpGet("{id}/comments")]
    public async Task<IActionResult> GetComments(string id)
    {
        var comments = await _store.ReadAsync(db =>
            db.Comments.Where(c => c.PostId == id).OrderBy(c => c.CreatedAt).ToList());
        return Ok(comments);
    }

    [HttpPost("{id}/comments")]
    public async Task<IActionResult> AddComment(string id, [FromBody] CreateCommentRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
            return BadRequest(new { message = "Comment text cannot be empty." });

        var currentUserId = !string.IsNullOrWhiteSpace(request.AuthorId)
            ? request.AuthorId.Trim()
            : HttpContext.GetCurrentUserId();

        var created = await _store.MutateAsync<CommentEntity?>(db =>
        {
            var post = db.Posts.FirstOrDefault(p => p.Id == id);
            if (post is null) return null;

            var parentId = !string.IsNullOrWhiteSpace(request.ParentCommentId)
                ? request.ParentCommentId.Trim()
                : (!string.IsNullOrWhiteSpace(request.ParentId) ? request.ParentId.Trim() : null);

            var commentId = !string.IsNullOrWhiteSpace(request.Id) && !db.Comments.Any(c => c.Id == request.Id)
                ? request.Id.Trim()
                : $"c_{Guid.NewGuid().ToString("N")[..10]}";

            var comment = new CommentEntity
            {
                Id = commentId,
                PostId = id,
                AuthorId = currentUserId,
                Text = request.Text.Trim(),
                ParentCommentId = parentId,
                ParentId = parentId,
                Reactions = new() { ["like"] = new List<string>() },
                CreatedAt = DateTime.UtcNow.ToString("O")
            };

            db.Comments.Add(comment);
            post.Comments.Add(comment);
            post.CommentsCount++;
            return comment;
        });

        if (created is null) return NotFound(new { message = $"Post '{id}' not found." });
        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpPost("{id}/share")]
    public async Task<IActionResult> Share(string id, [FromBody] SharePostRequest? request)
    {
        request ??= new SharePostRequest();
        var currentUserId = !string.IsNullOrWhiteSpace(request.AuthorId)
            ? request.AuthorId.Trim()
            : HttpContext.GetCurrentUserId();

        var result = await _store.MutateAsync<(PostEntity? Original, PostEntity? Shared)>(db =>
        {
            var post = db.Posts.FirstOrDefault(p => p.Id == id);
            if (post is null) return (null, null);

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

                var sharedId = !string.IsNullOrWhiteSpace(request.NewPostId) && !db.Posts.Any(p => p.Id == request.NewPostId)
                    ? request.NewPostId.Trim()
                    : $"p_{Guid.NewGuid().ToString("N")[..10]}";

                var contentText = request.Quote ?? request.Thought ?? request.Content
                                  ?? (isGroupShare ? $"Shared coursework from {post.CourseCode}" : string.Empty);

                newPost = new PostEntity
                {
                    Id = sharedId,
                    AuthorId = currentUserId,
                    GroupId = isGroupShare && !string.IsNullOrWhiteSpace(request.GroupId) ? request.GroupId.Trim() : null,
                    Title = !string.IsNullOrWhiteSpace(request.Title)
                        ? request.Title.Trim()
                        : (isGroupShare ? $"[Shared] {post.Title}" : $"Quote: {post.Title}"),
                    Content = contentText.Trim(),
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

            return (post, newPost);
        });

        if (result.Original is null) return NotFound(new { message = $"Post '{id}' not found." });
        return Ok(new { post = result.Original, newPost = result.Shared });
    }
}
