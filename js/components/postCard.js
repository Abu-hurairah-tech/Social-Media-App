/**
 * Academic Coursework Showcase — Post Card UI Component
 * js/components/postCard.js
 *
 * Renders individual coursework showcase post cards with author meta,
 * subject badges, syntax-highlighted code snippets, media attachments,
 * multi-reactions bar (like, heart/love, celebrate, idea, thinking),
 * interactive action tray, nested comments, and post share modal.
 */

import { state } from '../store/state.js';
import { apiClient } from '../services/apiClient.js';
import { openModal } from './modal.js';
import { getBasePath } from './navbar.js';
import { resolveUserAvatar } from '../utils/avatar.js';
import { renderSafeMarkdown } from '../utils/markdown.js';

export const createModal = openModal;

const REACTION_KEYS = ['like', 'heart', 'celebrate', 'idea', 'thinking'];

const REACTION_META = {
  like: {
    label: 'Like',
    icon: (size, fill) => `<svg width="${size}" height="${size}" viewBox="0 0 24 24" fill="${fill}" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M14 9V5a3 3 0 0 0-3-3l-4 9v11h11.28a2 2 0 0 0 2-1.7l1.38-9a2 2 0 0 0-2-2.3zM7 22H4a2 2 0 0 1-2-2v-7a2 2 0 0 1 2-2h3"></path></svg>`
  },
  heart: {
    label: 'Love',
    icon: (size, fill) => `<svg width="${size}" height="${size}" viewBox="0 0 24 24" fill="${fill}" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M19 14c1.49-1.46 3-3.21 3-5.5A5.5 5.5 0 0 0 16.5 3c-1.76 0-3 .5-4.5 2-1.5-1.5-2.74-2-4.5-2A5.5 5.5 0 0 0 2 8.5c0 2.3 1.5 4.05 3 5.5l7 7Z"></path></svg>`
  },
  celebrate: {
    label: 'Celebrate',
    icon: (size, fill) => `<svg width="${size}" height="${size}" viewBox="0 0 24 24" fill="${fill}" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 2l2.4 6.6L21 11l-6.6 2.4L12 20l-2.4-6.6L3 11l6.6-2.4L12 2z"></path></svg>`
  },
  idea: {
    label: 'Insightful',
    icon: (size, fill) => `<svg width="${size}" height="${size}" viewBox="0 0 24 24" fill="${fill}" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M15 14c.2-1 .7-1.7 1.5-2.5 1-.9 1.5-2.2 1.5-3.5A6 6 0 0 0 6 8c0 1 .2 2.2 1.5 3.5.7.7 1.3 1.5 1.5 2.5"></path><path d="M9 18h6"></path><path d="M10 22h4"></path></svg>`
  },
  thinking: {
    label: 'Curious',
    icon: (size, fill) => `<svg width="${size}" height="${size}" viewBox="0 0 24 24" fill="${fill}" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><circle cx="12" cy="12" r="10"></circle><path d="M9.09 9a3 3 0 0 1 5.83 1c0 2-3 3-3 3"></path><line x1="12" y1="17" x2="12.01" y2="17"></line></svg>`
  }
};

function getReactionSvg(key, size = 16, filled = false) {
  const meta = REACTION_META[key] || REACTION_META.like;
  return meta.icon(size, filled ? 'currentColor' : 'none');
}

function getUserActiveReaction(reactions, userId) {
  if (!reactions || typeof reactions !== 'object') return null;
  for (const key of REACTION_KEYS) {
    if (Array.isArray(reactions[key]) && reactions[key].includes(userId)) {
      return key;
    }
  }
  return null;
}

function renderReactionChipsHtml(reactions) {
  const chips = REACTION_KEYS.map((key) => {
    const count = Array.isArray(reactions[key]) ? reactions[key].length : 0;
    if (count <= 0) return '';
    const label = REACTION_META[key].label;
    return `<span class="reaction-chip" title="${label}" aria-label="${count} ${label}">${getReactionSvg(key, 12, false)}<span>${count}</span></span>`;
  }).filter(Boolean);

  return `
    <div class="post-reaction-chips">
      ${chips.length > 0 ? chips.join('') : '<span class="font-xs text-muted">Be the first to react</span>'}
    </div>
  `;
}

let globalPopoverListenerAttached = false;
let globalRealtimeListenersAttached = false;
const cardCommentRenderers = typeof WeakMap !== 'undefined' ? new WeakMap() : null;

function ensureGlobalRealtimeListeners() {
  if (globalRealtimeListenersAttached) return;
  if (typeof state === 'undefined' || typeof state.subscribe !== 'function') return;
  if (typeof document === 'undefined' || typeof document.getElementById !== 'function') return;
  globalRealtimeListenersAttached = true;

  const updateCommentUi = (postId) => {
    if (!postId) return;
    const card = document.getElementById(`post-${postId}`);
    if (!card) return;

    const updatedPost = state.getPostById(postId);
    const countSpan = card.querySelector(`#counter-comments-${postId}`);
    if (countSpan && updatedPost) {
      countSpan.textContent = `${updatedPost.commentsCount || 0} comments`;
      countSpan.classList.remove('rt-pulse');
      void countSpan.offsetWidth;
      countSpan.classList.add('rt-pulse');
    }

    const section = card.querySelector(`#commentsSection-${postId}`);
    if (section && !section.classList.contains('hidden')) {
      const renderFn = cardCommentRenderers ? cardCommentRenderers.get(card) : null;
      if (typeof renderFn === 'function') {
        const commentInput = card.querySelector(`#commentInput-${postId}`);
        const draftValue = commentInput ? commentInput.value : null;
        const hadFocus = commentInput && document.activeElement === commentInput;
        renderFn();
        if (commentInput && draftValue !== null) commentInput.value = draftValue;
        if (commentInput && hadFocus) commentInput.focus();
      }
    }
  };

  state.subscribe('comment:added', (payload) => {
    if (payload && payload.postId) updateCommentUi(payload.postId);
  });

  state.subscribe('comment:removed', (payload) => {
    if (payload && payload.postId) updateCommentUi(payload.postId);
  });

  state.subscribe('comment:updated', (payload) => {
    if (payload && payload.postId) updateCommentUi(payload.postId);
  });

  state.subscribe('reaction:toggled', (payload) => {
    if (!payload || !payload.postId) return;
    const card = document.getElementById(`post-${payload.postId}`);
    if (card) refreshPostReactions(card, payload.postId);
  });

  state.subscribe('posts:shared', (payload) => {
    if (!payload || !payload.postId) return;
    const card = document.getElementById(`post-${payload.postId}`);
    if (!card) return;
    const updatedPost = state.getPostById(payload.postId);
    const shareSpan = card.querySelector(`#counter-shares-${payload.postId}`);
    if (shareSpan && updatedPost) {
      shareSpan.textContent = `${updatedPost.sharesCount || 0} shares`;
    }
  });
}

function ensureGlobalPopoverListener() {
  if (globalPopoverListenerAttached) return;
  if (typeof document === 'undefined' || typeof document.addEventListener !== 'function') return;
  globalPopoverListenerAttached = true;

  document.addEventListener('click', (e) => {
    if (typeof document.querySelectorAll !== 'function') return;
    document.querySelectorAll('.reaction-picker-popover:not(.hidden)').forEach((popover) => {
      const tray = popover.closest('.post-action-tray');
      if (!tray || !tray.contains(e.target)) {
        popover.classList.add('hidden');
      }
    });
  });
}

/**
 * Resolves relative asset paths when rendered from subdirectories (e.g. pages/)
 * @param {string} relPath
 * @param {string} base
 * @returns {string}
 */
function resolvePath(relPath, base = '') {
  if (!relPath || typeof relPath !== 'string') return '';
  if (/^(https?:|data:|\/|\.\.)/i.test(relPath)) return relPath;
  return `${base}${relPath}`;
}

/**
 * HTML-escape helper preventing XSS in user-authored posts and comments
 * @param {string} str
 * @returns {string}
 */
export function escapeHtml(str) {
  if (str === null || str === undefined) return '';
  return String(str)
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;');
}

/**
 * Formats ISO timestamp to human-friendly relative time string
 * @param {string} isoString
 * @returns {string}
 */
export function formatRelativeTime(isoString) {
  if (!isoString) return 'Just now';
  try {
    const now = new Date();
    const date = new Date(isoString);
    if (isNaN(date.getTime())) return 'Recently';
    const diffSec = Math.floor((now - date) / 1000);
    if (diffSec < 60) return 'Just now';
    const diffMin = Math.floor(diffSec / 60);
    if (diffMin < 60) return `${diffMin}m ago`;
    const diffHour = Math.floor(diffMin / 60);
    if (diffHour < 24) return `${diffHour}h ago`;
    const diffDay = Math.floor(diffHour / 24);
    if (diffDay < 7) return `${diffDay}d ago`;
    return date.toLocaleDateString('en-US', { month: 'short', day: 'numeric' });
  } catch (e) {
    return 'Recently';
  }
}

/**
 * Computes author initials fallback when avatar image is unavailable
 * @param {string} name
 * @returns {string}
 */
export function getAuthorInitials(name = '') {
  const parts = String(name).trim().split(/\s+/);
  if (parts.length >= 2) {
    return (parts[0][0] + parts[parts.length - 1][0]).toUpperCase();
  }
  return (name[0] || 'U').toUpperCase();
}

/**
 * Returns specialized badge color class by coursework department/prefix
 * @param {string} courseCode
 * @returns {string}
 */
export function getCourseCategoryBadgeClass(courseCode = '') {
  const code = String(courseCode).toUpperCase();
  if (code.startsWith('CS') || code.startsWith('SEC')) return 'badge-course-cs';
  if (code.startsWith('MATH') || code.startsWith('STAT')) return 'badge-course-math';
  if (code.startsWith('AI') || code.startsWith('ROB') || code.startsWith('BIO')) return 'badge-course-engineering';
  if (code.startsWith('WT') || code.startsWith('SE') || code.startsWith('DES')) return 'badge-course-design';
  return 'badge-course-cs';
}

/**
 * Renders a single post card article DOM element
 * @param {Object} post - Coursework post entity from state store
 * @param {Object} options - Configuration overrides
 * @returns {HTMLElement} <article class="card post-card">
 */
export function renderPostCard(post, options = {}) {
  if (!post || typeof post !== 'object') {
    const placeholder = document.createElement('article');
    placeholder.className = 'card post-card';
    placeholder.textContent = 'Post unavailable';
    return placeholder;
  }

  const base = options.basePath !== undefined ? options.basePath : getBasePath();
  const currentUser = state.getCurrentUser();
  const currentUserId = currentUser ? currentUser.id : 'u1';
  const author = state.getUserById(post.authorId) || {
    id: post.authorId || 'u1',
    name: 'Student Scholar',
    major: 'Computer Science',
    semester: 'Fall 2026',
    avatar: 'assets/images/avatar-1.svg'
  };

  const card = document.createElement('article');
  card.className = 'card post-card';
  card.id = `post-${post.id}`;
  card.dataset.postId = post.id;

  // Safe reaction extraction
  const reactions = post.reactions || { like: [], heart: [], celebrate: [], idea: [], thinking: [] };
  const commentsCount = typeof post.commentsCount === 'number' ? post.commentsCount : 0;
  const sharesCount = typeof post.sharesCount === 'number' ? post.sharesCount : 0;

  // Author details & initials fallback
  const initials = getAuthorInitials(author.name);
  const courseClass = getCourseCategoryBadgeClass(post.courseCode);
  const relativeTime = formatRelativeTime(post.createdAt);

  // Tags rendering
  const tagsHtml = Array.isArray(post.tags) && post.tags.length > 0
    ? `<div class="post-tags">
        ${post.tags.map((t) => `<span class="post-tag">${escapeHtml(t)}</span>`).join('')}
       </div>`
    : '';

function highlightCodeSnippet(rawCode) {
  const keywords = new Set([
    'func', 'go', 'return', 'const', 'let', 'var', 'export', 'function', 'pub', 'fn', 'if',
    'else', 'process', 'input', 'output', 'script', 'tag', 'cpus', 'memory', 'uint64', 'mut', 'for', 'in'
  ]);
  return String(rawCode || '').split('\n').map((line, i) => {
    const escaped = escapeHtml(line);
    let highlighted;
    const trimmed = line.trim();
    if (trimmed.startsWith('//') || trimmed.startsWith('#')) {
      highlighted = `<span class="syn-cm">${escaped}</span>`;
    } else {
      highlighted = escaped
        .replace(/(&quot;[^&]*&quot;|&#39;[^&]*&#39;)/g, '<span class="syn-str">$1</span>')
        .replace(/\b([A-Za-z_][A-Za-z0-9_]*)\b/g, (word) => (keywords.has(word) ? `<span class="syn-kw">${word}</span>` : word))
        .replace(/\b(\d+)\b/g, '<span class="syn-num">$1</span>');
    }
    return `<div class="code-line"><span class="code-ln">${i + 1}</span><span>${highlighted || ' '}</span></div>`;
  }).join('');
}

  // Code snippet rendering
  const codeSnippetHtml = post.codeSnippet
    ? `<div class="post-code-wrapper">
        <div class="post-code-header">
          <span>CODE ARTIFACT // ${escapeHtml(post.courseCode || 'LAB')}</span>
          <button type="button" class="btn-copy-code" data-post-id="${escapeHtml(post.id)}" aria-label="Copy code snippet">Copy</button>
        </div>
        <pre class="post-code-block"><code>${highlightCodeSnippet(post.codeSnippet)}</code></pre>
       </div>`
    : '';

  // Media preview rendering (supports uploaded images AND PDFs!)
  const mediaSrc = resolvePath(post.media || post.mediaUrl || '', base);
  const isPdf = Boolean(mediaSrc && /\.pdf(\?|$)/i.test(mediaSrc));
  const loadingAttr = mediaSrc && mediaSrc.toLowerCase().endsWith('.svg') ? '' : ' loading="lazy"';
  const mediaHtml = mediaSrc
    ? (isPdf
        ? `<a href="${escapeHtml(mediaSrc)}" target="_blank" rel="noopener noreferrer" class="post-pdf-card">
            <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" aria-hidden="true"><path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"></path><polyline points="14 2 14 8 20 8"></polyline><line x1="16" y1="13" x2="8" y2="13"></line><line x1="16" y1="17" x2="8" y2="17"></line></svg>
            <span class="post-pdf-meta"><strong>Coursework PDF Artifact</strong><span class="font-mono font-xs text-muted">Open document in new tab &nearr;</span></span>
           </a>`
        : `<div class="post-media-container">
            <img src="${escapeHtml(mediaSrc)}" alt="Showcase coursework artifact" class="post-media-image"${loadingAttr} />
           </div>`)
    : '';

  // Shared / quoted original post embed rendering
  let sharedEmbedHtml = '';
  if (post.originalPost && typeof post.originalPost === 'object') {
    const orig = post.originalPost;
    const origAuthor = orig.authorId ? state.getUserById(orig.authorId) : null;
    const origCourseClass = getCourseCategoryBadgeClass(orig.courseCode || 'GEN101');
    const origContent = String(orig.content || '');
    const snippet = origContent.length > 260 ? `${origContent.slice(0, 260)}…` : origContent;
    sharedEmbedHtml = `
      <div class="shared-post-embed" data-original-post-id="${escapeHtml(orig.id || '')}">
        <div class="shared-post-embed-header">
          <span class="badge badge-course ${origCourseClass} badge-xs">${escapeHtml(orig.courseCode || 'Coursework')}</span>
          <span class="font-xs text-muted">Originally shared by <strong>${escapeHtml(origAuthor ? origAuthor.name : 'Student Scholar')}</strong></span>
        </div>
        ${orig.title ? `<h4 class="shared-post-embed-title">${escapeHtml(orig.title)}</h4>` : ''}
        ${snippet ? `<p class="shared-post-embed-text">${escapeHtml(snippet)}</p>` : ''}
      </div>
    `;
  }

  // Reaction chip icons (crisp monochrome SVGs, zero emojis)
  const reactionChipsHtml = renderReactionChipsHtml(reactions);

  // Determine active user reaction & bookmark state
  const activeReactionKey = getUserActiveReaction(reactions, currentUserId);
  const isReacted = Boolean(activeReactionKey);
  const activeReactionMeta = activeReactionKey ? REACTION_META[activeReactionKey] : REACTION_META.like;
  const isBookmarked = typeof state.isPostBookmarked === 'function' ? state.isPostBookmarked(post.id) : false;

  card.innerHTML = `
    <!-- Header: Author Avatar, Academic Semester, Coursework Pill, Timestamp -->
    <header class="post-header">
      <div class="post-author-box">
        <span class="avatar avatar-md">
          <img src="${escapeHtml(resolveUserAvatar(author.avatar, author.name, base))}" alt="${escapeHtml(author.name)}" onerror="this.onerror=null;this.parentElement.innerHTML='<div class=\\'avatar-fallback\\'>${escapeHtml(initials)}</div>';" />
        </span>
        <div class="post-author-details">
          <div class="post-author-name-row">
            <a href="${escapeHtml(base)}pages/profile.html?userId=${escapeHtml(author.id)}" class="post-author-name">${escapeHtml(author.name)}</a>
            ${author.isVerifiedScholar ? `<span class="verified-scholar-badge" title="Verified Scholar" aria-label="Verified Scholar"><svg width="13" height="13" viewBox="0 0 24 24" fill="currentColor"><path d="M12 2l2.4 2.4 3.4-.5.5 3.4L20.7 9.7 19.3 12l1.4 2.3-2.4 2.4-.5 3.4-3.4-.5L12 22l-2.4-2.4-3.4.5-.5-3.4L3.3 14.3 4.7 12 3.3 9.7l2.4-2.4.5-3.4 3.4.5L12 2zm-1 14l6-6-1.4-1.4L11 13.2 8.4 10.6 7 12l4 4z"/></svg></span>` : ''}
            ${author.role === 'Faculty' || author.role === 'Admin' ? `<span class="badge role-pill role-pill--${escapeHtml(author.role.toLowerCase())} badge-xs">${escapeHtml(author.role)}</span>` : ''}
            <span class="badge badge-secondary badge-xs">${escapeHtml(author.major || 'Computing')} &bull; ${escapeHtml(author.semester || 'Fall 2026')}</span>
          </div>
          <div class="post-meta-badges">
            <span class="badge badge-course ${courseClass} badge-xs">${escapeHtml(post.courseCode || 'GEN101')}</span>
            <span class="text-muted">&bull;</span>
            <time class="post-timestamp" datetime="${escapeHtml(post.createdAt)}">${relativeTime}</time>
          </div>
        </div>
      </div>
      <div class="post-header-options">
        <button type="button" class="btn btn-ghost btn-icon-sm btn-post-options" aria-label="Post options menu">
          <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
            <circle cx="12" cy="12" r="1"></circle>
            <circle cx="19" cy="12" r="1"></circle>
            <circle cx="5" cy="12" r="1"></circle>
          </svg>
        </button>
      </div>
    </header>

    <!-- Post Body: Title, Content Text, Code Snippets, Media Attachments, Tags -->
    <div class="post-body">
      ${post.title ? `<h3 class="post-title">${escapeHtml(post.title)}</h3>` : ''}
      <div class="post-text markdown-body">${renderSafeMarkdown(post.content)}</div>
      ${codeSnippetHtml}
      ${mediaHtml}
      ${sharedEmbedHtml}
      ${tagsHtml}
    </div>

    <!-- Reaction & Discussion Counters Summary Bar -->
    <div class="post-reactions-summary">
      <div class="reactions-summary-left">
        ${reactionChipsHtml}
      </div>
      <div class="post-counters font-xs text-muted">
        <span class="counter-comments" id="counter-comments-${post.id}">${commentsCount} comments</span>
        <span>&bull;</span>
        <span class="counter-shares" id="counter-shares-${post.id}">${sharesCount} shares</span>
      </div>
    </div>

    <!-- Interactive Action Tray: Multi-Reactions Bar, Comment Toggle, Share Modal -->
    <div class="post-action-tray">
      <!-- Reaction Picker Popover (Hidden by default, crisp SVG icons) -->
      <div class="reactions-popover reaction-picker-popover hidden" id="reactionPopover-${post.id}" role="toolbar" aria-label="Coursework reactions">
        ${REACTION_KEYS.map((key) => `
          <button type="button" class="reaction-picker-btn ${activeReactionKey === key ? 'is-selected' : ''}" data-reaction="${key}" aria-label="React with ${REACTION_META[key].label}" title="${REACTION_META[key].label}">
            ${getReactionSvg(key, 17, activeReactionKey === key)}
          </button>
        `).join('')}
      </div>

      <!-- Main Action Buttons -->
      <button type="button" class="post-action-btn btn-reaction-toggle ${isReacted ? 'active' : ''}" data-active-reaction="${activeReactionKey || ''}" aria-label="${isReacted ? `${activeReactionMeta.label} reaction active` : 'React to post'}" id="btnReaction-${post.id}">
        <span class="reaction-btn-icon">${getReactionSvg(activeReactionKey || 'like', 16, isReacted)}</span>
        <span class="reaction-btn-label">${activeReactionMeta.label}</span>
      </button>

      <button type="button" class="post-action-btn btn-comment-toggle" aria-label="Toggle comments for post" id="btnCommentToggle-${post.id}">
        <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
          <path d="M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z"></path>
        </svg>
        <span>Comment</span>
      </button>

      <button type="button" class="post-action-btn btn-share-post" aria-label="Open post share modal" id="btnShare-${post.id}">
        <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
          <circle cx="18" cy="5" r="3"></circle>
          <circle cx="6" cy="12" r="3"></circle>
          <circle cx="18" cy="19" r="3"></circle>
          <line x1="8.59" y1="13.51" x2="15.42" y2="17.49"></line>
          <line x1="15.41" y1="6.51" x2="8.59" y2="10.49"></line>
        </svg>
        <span>Repost</span>
      </button>

      <button type="button" class="post-action-btn btn-save-post ${isBookmarked ? 'active' : ''}" aria-label="${isBookmarked ? 'Remove bookmark' : 'Save post'}" id="btnSave-${post.id}">
        <svg width="18" height="18" viewBox="0 0 24 24" fill="${isBookmarked ? 'currentColor' : 'none'}" stroke="currentColor" stroke-width="2">
          <path d="m19 21-7-4-7 4V5a2 2 0 0 1 2-2h10a2 2 0 0 1 2 2v16z"></path>
        </svg>
        <span class="save-btn-label">${isBookmarked ? 'Saved' : 'Save'}</span>
      </button>
    </div>

    <!-- Comments Section Container (Toggled via Comment button) -->
    <section class="post-comments-section hidden" id="commentsSection-${post.id}" aria-label="Coursework peer reviews and comments">
      <!-- Comment Composer Input -->
      <form class="comment-composer-form" id="commentForm-${post.id}">
        <span class="avatar avatar-sm">
          <img src="${escapeHtml(resolveUserAvatar(currentUser ? currentUser.avatar : '', currentUser ? currentUser.name : 'User', base))}" alt="User Avatar" onerror="this.onerror=null;this.parentElement.innerHTML='<div class=\\'avatar-fallback\\'>${escapeHtml(getAuthorInitials(currentUser ? currentUser.name : 'User'))}</div>';" />
        </span>
        <input
          type="text"
          class="comment-input"
          id="commentInput-${post.id}"
          placeholder="Write academic feedback, peer review, or ask a question..."
          aria-label="Add peer comment on coursework"
          required
        />
        <button type="submit" class="btn btn-primary btn-comment-submit" aria-label="Submit comment">
          <span>Reply</span>
        </button>
      </form>

      <!-- Comments List (Threaded & Nested) -->
      <ul class="comments-list" id="commentsList-${post.id}">
        <!-- Dynamically rendered nested comments -->
      </ul>
    </section>
  `;

  // Attach interactive behavior
  attachPostCardListeners(card, post, base);

  return card;
}

/**
 * Attaches event listeners for reactions, comments, and sharing
 * @param {HTMLElement} card
 * @param {Object} post
 * @param {string} base
 */
function attachPostCardListeners(card, post, base = '') {
  const reactionBtn = card.querySelector(`#btnReaction-${post.id}`);
  const popover = card.querySelector(`#reactionPopover-${post.id}`);
  const commentToggleBtn = card.querySelector(`#btnCommentToggle-${post.id}`);
  const commentsSection = card.querySelector(`#commentsSection-${post.id}`);
  const commentForm = card.querySelector(`#commentForm-${post.id}`);
  const commentInput = card.querySelector(`#commentInput-${post.id}`);
  const commentsList = card.querySelector(`#commentsList-${post.id}`);
  const shareBtn = card.querySelector(`#btnShare-${post.id}`);
  const saveBtn = card.querySelector(`#btnSave-${post.id}`);
  const copyCodeBtn = card.querySelector('.btn-copy-code');
  const optionsBtn = card.querySelector('.btn-post-options');

  if (copyCodeBtn) {
    copyCodeBtn.addEventListener('click', (e) => {
      e.stopPropagation();
      const snippet = post.codeSnippet || '';
      if (navigator.clipboard && typeof navigator.clipboard.writeText === 'function') {
        navigator.clipboard.writeText(snippet).catch(() => {});
      }
      copyCodeBtn.textContent = 'Copied!';
      setTimeout(() => { copyCodeBtn.textContent = 'Copy'; }, 1600);
    });
  }

  if (saveBtn) {
    saveBtn.addEventListener('click', (e) => {
      e.stopPropagation();
      if (typeof state.toggleBookmark !== 'function') return;
      const saved = state.toggleBookmark(post.id);
      saveBtn.classList.toggle('active', saved);
      const svg = saveBtn.querySelector('svg');
      if (svg) svg.setAttribute('fill', saved ? 'currentColor' : 'none');
      const label = saveBtn.querySelector('.save-btn-label');
      if (label) label.textContent = saved ? 'Saved' : 'Save';
    });
  }

  // 0. Post Options Menu Modal (View Profile, Copy Link, Delete Own Post)
  if (optionsBtn) {
    optionsBtn.addEventListener('click', (e) => {
      e.stopPropagation();
      const currentUser = state.getCurrentUser();
      const author = state.getUserById(post.authorId) || { id: post.authorId || 'u1', name: 'Student Scholar' };
      const isOwner = Boolean(currentUser && post.authorId === currentUser.id);
      const postUrl = typeof window !== 'undefined' && window.location
        ? `${window.location.origin}${window.location.pathname}#post-${post.id}`
        : `https://showcase.university.edu/feed#post-${post.id}`;

      const body = document.createElement('div');
      body.className = 'flex flex-col gap-2';
      body.innerHTML = `
        <a href="${escapeHtml(base)}pages/profile.html?userId=${encodeURIComponent(author.id)}" class="btn btn-outline btn-block">
          View ${escapeHtml(author.name)}'s Profile
        </a>
        <button type="button" class="btn btn-secondary btn-block" id="btnOptionCopyLink">
          Copy Direct Showcase Link
        </button>
        ${!isOwner ? `<button type="button" class="btn btn-outline btn-block text-danger" id="btnOptionReportPost">Report Showcase</button>` : ''}
        ${isOwner ? `<button type="button" class="btn btn-danger btn-block" id="btnOptionDeletePost">Delete Post</button>` : ''}
        <p class="font-xs text-success text-center hidden mt-1" id="optionCopyFeedback">Link copied to clipboard!</p>
      `;

      const modal = createModal({
        title: 'Post Options',
        content: body,
        size: 'sm',
        footerButtons: [
          { label: 'Close', className: 'btn btn-ghost', onClick: (m) => m.close() }
        ]
      });

      const copyOptBtn = body.querySelector('#btnOptionCopyLink');
      const copyFb = body.querySelector('#optionCopyFeedback');
      if (copyOptBtn) {
        copyOptBtn.addEventListener('click', () => {
          if (typeof navigator !== 'undefined' && navigator.clipboard && navigator.clipboard.writeText) {
            navigator.clipboard.writeText(postUrl).catch(() => {});
          }
          if (copyFb) copyFb.classList.remove('hidden');
        });
      }

      const reportOptBtn = body.querySelector('#btnOptionReportPost');
      if (reportOptBtn) {
        reportOptBtn.addEventListener('click', () => {
          modal.close();
          openReportModal('post', post.id, post.id);
        });
      }

      const deleteOptBtn = body.querySelector('#btnOptionDeletePost');
      if (deleteOptBtn) {
        deleteOptBtn.addEventListener('click', () => {
          state.deletePost(post.id);
          modal.close();
          if (card && card.parentNode) {
            card.parentNode.removeChild(card);
          }
        });
      }
    });
  }

  // 1. Reactions Toggle & Multi-Reactions Popover
  if (reactionBtn && popover) {
    let hideTimeout = null;

    const showPopover = () => {
      clearTimeout(hideTimeout);
      popover.classList.remove('hidden');
    };

    const hidePopover = () => {
      hideTimeout = setTimeout(() => {
        popover.classList.add('hidden');
      }, 300);
    };

    // Hover triggers
    reactionBtn.addEventListener('mouseenter', showPopover);
    reactionBtn.addEventListener('mouseleave', hidePopover);
    popover.addEventListener('mouseenter', showPopover);
    popover.addEventListener('mouseleave', hidePopover);

    // Direct click trigger: displays popover if hidden, otherwise toggles active/default reaction
    reactionBtn.addEventListener('click', (e) => {
      e.stopPropagation();
      if (popover.classList.contains('hidden')) {
        showPopover();
      } else {
        try {
          const currentActive = reactionBtn.dataset.activeReaction || 'like';
          state.toggleReaction(post.id, currentActive);
          refreshPostReactions(card, post.id);
          popover.classList.add('hidden');
        } catch (err) {
          console.error('Reaction toggle error:', err);
        }
      }
    });

    // Multi-reactions button click
    popover.querySelectorAll('.reaction-picker-btn').forEach((btn) => {
      btn.addEventListener('click', (e) => {
        e.stopPropagation();
        const reactionType = btn.dataset.reaction || 'like';
        try {
          state.toggleReaction(post.id, reactionType);
          popover.classList.add('hidden');
          refreshPostReactions(card, post.id);
        } catch (err) {
          console.error('Multi-reaction error:', err);
        }
      });
    });

    // Close popovers via single delegated module-level click listener
    ensureGlobalPopoverListener();
  }

  function openReportModal(targetType, targetId, postId) {
    const form = document.createElement('form');
    form.innerHTML = `
      <div class="form-group">
        <label class="form-label font-xs" for="reportReasonInput">Reason for reporting this ${escapeHtml(targetType)}</label>
        <textarea id="reportReasonInput" class="form-control form-control-sm" rows="3" placeholder="e.g., Plagiarism, spam, off-topic, or academic integrity violation..." required></textarea>
      </div>
      <div id="reportFeedback" class="font-xs hidden mt-2"></div>
    `;
    const m = createModal({
      title: `Report ${targetType === 'comment' ? 'Comment' : 'Coursework Showcase'}`,
      content: form,
      size: 'sm',
      footerButtons: [
        { label: 'Cancel', className: 'btn btn-ghost btn-sm', onClick: (dlg) => dlg.close() },
        {
          label: 'Submit Report',
          className: 'btn btn-danger btn-sm',
          onClick: async (dlg) => {
            const reason = form.querySelector('#reportReasonInput')?.value.trim();
            const fb = form.querySelector('#reportFeedback');
            if (!reason) return;
            const res = await apiClient.createReport({ targetType, targetId, postId, reason });
            if (fb) {
              fb.classList.remove('hidden');
              if (res && res.ok) {
                fb.className = 'font-xs text-success mt-2';
                fb.textContent = 'Report submitted to the Faculty/Admin moderation queue.';
                setTimeout(() => dlg.close(), 900);
              } else {
                fb.className = 'font-xs text-danger mt-2';
                fb.textContent = (res && res.data && res.data.message) || 'Could not submit report right now.';
              }
            }
          }
        }
      ]
    });
    return m;
  }

  // 2. Threaded Nested Comments Rendering & Handlers
  function renderCommentItem(c, isReply = false) {
    const currentUser = state.getCurrentUser();
    const currentUserId = currentUser ? currentUser.id : 'u1';
    const isCommentOwner = c.authorId === currentUserId;
    const isPostOwner = post.authorId === currentUserId;
    const isMod = currentUser && (currentUser.role === 'Admin' || currentUser.role === 'Faculty');
    const canDelete = isCommentOwner || isPostOwner || isMod;

    const likesArr = c.reactions && Array.isArray(c.reactions.like) ? c.reactions.like : [];
    const likedByMe = likesArr.includes(currentUserId);

    const commentAuthor = state.getUserById(c.authorId) || {
      name: 'Peer Scholar',
      avatar: 'assets/images/avatar-2.svg',
      major: 'Scholar'
    };
    const cInitials = getAuthorInitials(commentAuthor.name);
    const cTime = formatRelativeTime(c.createdAt);
    const avatarClass = isReply ? 'avatar-xs' : 'avatar-sm';

    return `
      <div class="comment-item ${isReply ? 'is-reply' : 'is-root'}" id="comment-${c.id}" data-comment-id="${c.id}">
        <span class="avatar ${avatarClass}">
          <img src="${escapeHtml(resolveUserAvatar(commentAuthor.avatar, commentAuthor.name, base))}" alt="${escapeHtml(commentAuthor.name)}" onerror="this.onerror=null;this.parentElement.innerHTML='<div class=\\'avatar-fallback\\'>${escapeHtml(cInitials)}</div>';" />
        </span>
        <div class="comment-bubble">
          <div class="comment-header">
            <div class="comment-header-left">
              <span class="comment-author-name">${escapeHtml(commentAuthor.name)}</span>
              ${commentAuthor.major ? `<span class="comment-author-meta text-muted font-xs">&bull; ${escapeHtml(commentAuthor.major)}</span>` : ''}
            </div>
            <time class="comment-time" datetime="${escapeHtml(c.createdAt || '')}">${cTime}${c.updatedAt ? ' &middot; <em>edited</em>' : ''}</time>
          </div>
          <p class="comment-text" id="commentText-${c.id}">${escapeHtml(c.text)}</p>
          <div class="comment-edit-composer hidden" id="editComposer-${c.id}">
            <form class="edit-comment-form" data-comment-id="${c.id}">
              <input type="text" class="comment-input edit-comment-input" value="${escapeHtml(c.text)}" required />
              <div class="reply-composer-actions">
                <button type="button" class="btn btn-ghost btn-xs btn-edit-cancel" data-comment-id="${c.id}">Cancel</button>
                <button type="submit" class="btn btn-primary btn-xs">Save</button>
              </div>
            </form>
          </div>
          <div class="comment-actions">
            <button type="button" class="btn-comment-action btn-comment-like ${likedByMe ? 'active' : ''}" data-comment-id="${c.id}" aria-label="Like comment">
              <span>${likedByMe ? 'Liked' : 'Like'}${likesArr.length > 0 ? ` (${likesArr.length})` : ''}</span>
            </button>
            <button type="button" class="btn-comment-reply" data-comment-id="${c.id}" aria-label="Reply to comment by ${escapeHtml(commentAuthor.name)}">
              <svg width="12" height="12" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                <polyline points="9 17 4 12 9 7"></polyline>
                <path d="M20 18v-2a4 4 0 0 0-4-4H4"></path>
              </svg>
              <span>Reply</span>
            </button>
            ${isCommentOwner ? `<button type="button" class="btn-comment-action btn-comment-edit" data-comment-id="${c.id}" aria-label="Edit comment">Edit</button>` : ''}
            ${canDelete ? `<button type="button" class="btn-comment-action btn-comment-delete text-danger" data-comment-id="${c.id}" aria-label="Delete comment">Delete</button>` : ''}
            ${!isCommentOwner ? `<button type="button" class="btn-comment-action btn-comment-report" data-comment-id="${c.id}" aria-label="Report comment">Report</button>` : ''}
          </div>
          <!-- Inline Reply Composer Targeting parentCommentId: comment.id -->
          <div class="comment-reply-composer hidden" id="replyComposer-${c.id}">
            <form class="reply-composer-form" data-parent-id="${c.id}">
              <input
                type="text"
                class="comment-input reply-input"
                placeholder="Write a reply to ${escapeHtml(commentAuthor.name)}..."
                aria-label="Write reply to ${escapeHtml(commentAuthor.name)}"
                required
              />
              <div class="reply-composer-actions">
                <button type="button" class="btn btn-ghost btn-sm btn-reply-cancel" data-comment-id="${c.id}">Cancel</button>
                <button type="submit" class="btn btn-primary btn-sm btn-reply-submit">Reply</button>
              </div>
            </form>
          </div>
        </div>
      </div>
    `;
  }

  const renderComments = () => {
    if (!commentsList) return;
    const comments = state.getCommentsForPost(post.id) || [];
    if (comments.length === 0) {
      commentsList.innerHTML = `<li class="font-xs text-muted text-center py-3">No peer reviews yet. Be the first to provide feedback!</li>`;
      return;
    }

    const allIds = new Set(comments.map((c) => c.id));
    const rootComments = comments.filter((c) => {
      const pId = c.parentCommentId || c.parentId;
      return !pId || !allIds.has(pId);
    });
    const getReplies = (parentId) => comments.filter((c) => (c.parentCommentId === parentId || c.parentId === parentId));

    function renderRepliesRecursively(parentId) {
      const children = getReplies(parentId);
      if (!children.length) return '';
      return children.map((child) => {
        return renderCommentItem(child, true) + renderRepliesRecursively(child.id);
      }).join('');
    }

    commentsList.innerHTML = rootComments.map((root) => {
      const repliesHtml = renderRepliesRecursively(root.id);
      return `
        <li class="comment-thread" id="thread-${root.id}">
          ${renderCommentItem(root, false)}
          ${repliesHtml ? `<div class="comment-replies-list">${repliesHtml}</div>` : '<div class="comment-replies-list"></div>'}
        </li>
      `;
    }).join('');

    // Attach "Reply" button click listener to show inline reply composer
    commentsList.querySelectorAll('.btn-comment-reply').forEach((btn) => {
      btn.addEventListener('click', (e) => {
        e.preventDefault();
        const commentId = btn.dataset.commentId;
        const composer = commentsList.querySelector(`#replyComposer-${commentId}`);
        if (composer) {
          const wasHidden = composer.classList.contains('hidden');
          commentsList.querySelectorAll('.comment-reply-composer').forEach((c) => c.classList.add('hidden'));
          if (wasHidden) {
            composer.classList.remove('hidden');
            const input = composer.querySelector('.reply-input');
            if (input) input.focus();
          }
        }
      });
    });

    // Attach Cancel button handler
    commentsList.querySelectorAll('.btn-reply-cancel').forEach((btn) => {
      btn.addEventListener('click', (e) => {
        e.preventDefault();
        const commentId = btn.dataset.commentId;
        const composer = commentsList.querySelector(`#replyComposer-${commentId}`);
        if (composer) composer.classList.add('hidden');
      });
    });

    // Attach submit handler on inline reply forms
    commentsList.querySelectorAll('.reply-composer-form').forEach((form) => {
      form.addEventListener('submit', (e) => {
        e.preventDefault();
        const parentId = form.dataset.parentId;
        const input = form.querySelector('.reply-input');
        const replyText = input ? input.value.trim() : '';
        if (!replyText) return;

        try {
          state.addComment(post.id, replyText, parentId);
          renderComments(); // Re-render without collapsing comments section

          const updatedPost = state.getPostById(post.id);
          const countSpan = card.querySelector(`#counter-comments-${post.id}`);
          if (countSpan && updatedPost) {
            countSpan.textContent = `${updatedPost.commentsCount || 0} comments`;
          }
        } catch (err) {
          console.error('Nested reply submission error:', err);
        }
      });
    });

    // Like comment handler
    commentsList.querySelectorAll('.btn-comment-like').forEach((btn) => {
      btn.addEventListener('click', () => {
        const cid = btn.dataset.commentId;
        if (typeof state.toggleCommentReaction === 'function') {
          state.toggleCommentReaction(post.id, cid);
          renderComments();
        }
      });
    });

    // Edit comment toggle & save handlers
    commentsList.querySelectorAll('.btn-comment-edit').forEach((btn) => {
      btn.addEventListener('click', () => {
        const cid = btn.dataset.commentId;
        const textEl = commentsList.querySelector(`#commentText-${cid}`);
        const editBox = commentsList.querySelector(`#editComposer-${cid}`);
        if (textEl) textEl.classList.add('hidden');
        if (editBox) {
          editBox.classList.remove('hidden');
          editBox.querySelector('.edit-comment-input')?.focus();
        }
      });
    });

    commentsList.querySelectorAll('.btn-edit-cancel').forEach((btn) => {
      btn.addEventListener('click', () => {
        const cid = btn.dataset.commentId;
        commentsList.querySelector(`#commentText-${cid}`)?.classList.remove('hidden');
        commentsList.querySelector(`#editComposer-${cid}`)?.classList.add('hidden');
      });
    });

    commentsList.querySelectorAll('.edit-comment-form').forEach((form) => {
      form.addEventListener('submit', (e) => {
        e.preventDefault();
        const cid = form.dataset.commentId;
        const input = form.querySelector('.edit-comment-input');
        const nextText = input ? input.value.trim() : '';
        if (!nextText) return;
        if (typeof state.editComment === 'function') {
          state.editComment(post.id, cid, nextText);
          renderComments();
        }
      });
    });

    // Delete comment handler
    commentsList.querySelectorAll('.btn-comment-delete').forEach((btn) => {
      btn.addEventListener('click', () => {
        const cid = btn.dataset.commentId;
        if (typeof state.deleteComment === 'function') {
          state.deleteComment(post.id, cid);
          renderComments();
          const updatedPost = state.getPostById(post.id);
          const countSpan = card.querySelector(`#counter-comments-${post.id}`);
          if (countSpan && updatedPost) {
            countSpan.textContent = `${updatedPost.commentsCount || 0} comments`;
          }
        }
      });
    });

    // Report comment handler
    commentsList.querySelectorAll('.btn-comment-report').forEach((btn) => {
      btn.addEventListener('click', () => {
        const cid = btn.dataset.commentId;
        openReportModal('comment', cid, post.id);
      });
    });
  };

  // Register card comment renderer for live real-time in-place updates
  if (cardCommentRenderers) {
    cardCommentRenderers.set(card, renderComments);
  }
  ensureGlobalRealtimeListeners();

  // Toggle comments section
  if (commentToggleBtn && commentsSection) {
    commentToggleBtn.addEventListener('click', () => {
      const isHidden = commentsSection.classList.contains('hidden');
      if (isHidden) {
        commentsSection.classList.remove('hidden');
        renderComments();
        if (commentInput) commentInput.focus();
      } else {
        commentsSection.classList.add('hidden');
      }
    });
  }

  // Top-level comment submission form
  if (commentForm && commentInput) {
    commentForm.addEventListener('submit', (e) => {
      e.preventDefault();
      const text = commentInput.value.trim();
      if (!text) return;

      try {
        state.addComment(post.id, text, null);
        commentInput.value = '';
        renderComments(); // Re-render without collapsing

        const updatedPost = state.getPostById(post.id);
        const countSpan = card.querySelector(`#counter-comments-${post.id}`);
        if (countSpan && updatedPost) {
          countSpan.textContent = `${updatedPost.commentsCount || 0} comments`;
        }
      } catch (err) {
        console.error('Comment addition error:', err);
      }
    });
  }

  // 3. Post Share Modal via createModal
  if (shareBtn) {
    shareBtn.addEventListener('click', () => {
      const groups = typeof state.getGroups === 'function' ? state.getGroups() : [];
      const courseClass = getCourseCategoryBadgeClass(post.courseCode);
      const postUrl = typeof window !== 'undefined' && window.location
        ? `${window.location.origin}${window.location.pathname}#post-${post.id}`
        : `https://showcase.university.edu/feed#post-${post.id}`;

      const groupOptionsHtml = groups.length > 0
        ? groups.map((g) => `<option value="${escapeHtml(g.id)}">${escapeHtml(g.name)} (${escapeHtml(g.code || 'GROUP')})</option>`).join('')
        : '<option value="" disabled>No active study groups available</option>';

      const modal = createModal({
        title: 'Share Coursework Showcase',
        content: `
          <div class="share-modal-container">
            <div class="share-post-preview mb-3">
              <span class="badge ${courseClass} badge-xs">${escapeHtml(post.courseCode || 'Coursework')}</span>
              <h4 class="font-sm font-bold text-primary mt-1">${escapeHtml(post.title || 'Coursework Showcase')}</h4>
              <p class="font-xs text-secondary mt-1">${escapeHtml(post.content || '')}</p>
            </div>

            <!-- Option 1: Share to Feed (with quote thought) -->
            <div class="share-option-card mb-3">
              <div class="share-option-header">
                <span class="share-option-icon"><svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"><path d="M12 20h9"></path><path d="M16.5 3.5a2.121 2.121 0 0 1 3 3L7 19l-4 1 1-4L16.5 3.5z"></path></svg></span>
                <strong class="font-sm text-primary">Share to Feed</strong>
              </div>
              <p class="font-xs text-muted mb-2">Quote this showcase onto your feed with academic commentary.</p>
              <textarea
                id="shareQuoteInput"
                class="form-control font-sm share-quote-input"
                rows="2"
                placeholder="Add your thoughts or review notes (optional)..."
                aria-label="Add quote thoughts for post"
              ></textarea>
              <div class="flex justify-end mt-2">
                <button type="button" class="btn btn-primary btn-sm btn-share-feed" id="btnConfirmShareFeed">
                  Share to Feed
                </button>
              </div>
            </div>

            <!-- Option 2: Share to Study Group -->
            <div class="share-option-card mb-3">
              <div class="share-option-header">
                <span class="share-option-icon"><svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"><path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2"></path><circle cx="9" cy="7" r="4"></circle><path d="M22 21v-2a4 4 0 0 0-3-3.87"></path><path d="M16 3.13a4 4 0 0 1 0 7.75"></path></svg></span>
                <strong class="font-sm text-primary">Share to Study Group</strong>
              </div>
              <p class="font-xs text-muted mb-2">Share directly with your group members and study cohort.</p>
              <div class="flex items-center gap-2">
                <select id="shareGroupSelect" class="form-control font-sm share-group-select" aria-label="Select study group" ${groups.length === 0 ? 'disabled' : ''}>
                  ${groupOptionsHtml}
                </select>
                <button type="button" class="btn btn-secondary btn-sm btn-share-group" id="btnConfirmShareGroup" ${groups.length === 0 ? 'disabled' : ''}>
                  Share to Group
                </button>
              </div>
            </div>

            <!-- Option 3: Copy Direct Link -->
            <div class="share-option-card">
              <div class="share-option-header">
                <span class="share-option-icon"><svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"><path d="M10 13a5 5 0 0 0 7.54.54l3-3a5 5 0 0 0-7.07-7.07l-1.72 1.71"></path><path d="M14 11a5 5 0 0 0-7.54-.54l-3 3a5 5 0 0 0 7.07 7.07l1.71-1.71"></path></svg></span>
                <strong class="font-sm text-primary">Direct Showcase Link</strong>
              </div>
              <div class="flex items-center gap-2 mt-2">
                <input
                  type="text"
                  id="sharePostUrlInput"
                  class="form-control font-sm share-url-input"
                  value="${escapeHtml(postUrl)}"
                  readonly
                  aria-label="Direct post link"
                />
                <button type="button" class="btn btn-secondary btn-sm btn-copy-link" id="btnCopyShareUrl" aria-label="Copy direct share link">
                  Copy Link
                </button>
              </div>
              <div class="copy-feedback-msg font-xs text-success hidden mt-1" id="shareCopyFeedback">Copied to clipboard!</div>
            </div>
          </div>
        `,
        footerButtons: [
          {
            label: 'Close',
            className: 'btn btn-ghost',
            onClick: (m) => m.close()
          }
        ]
      });

      // Attach modal interactive listeners
      setTimeout(() => {
        const copyBtn = document.getElementById('btnCopyShareUrl');
        const urlInput = document.getElementById('sharePostUrlInput');
        const feedbackMsg = document.getElementById('shareCopyFeedback');
        const shareFeedBtn = document.getElementById('btnConfirmShareFeed');
        const shareGroupBtn = document.getElementById('btnConfirmShareGroup');
        const quoteInput = document.getElementById('shareQuoteInput');
        const groupSelect = document.getElementById('shareGroupSelect');

        // Copy direct link action
        if (copyBtn && urlInput) {
          copyBtn.addEventListener('click', () => {
            urlInput.select();
            let success = false;
            if (typeof navigator !== 'undefined' && navigator.clipboard && navigator.clipboard.writeText) {
              navigator.clipboard.writeText(urlInput.value).catch(() => {});
              success = true;
            }
            if (!success && typeof document !== 'undefined' && document.execCommand) {
              try {
                document.execCommand('copy');
                success = true;
              } catch (e) {}
            }
            const originalText = copyBtn.textContent;
            copyBtn.textContent = 'Copied to clipboard!';
            copyBtn.classList.add('btn-success');
            if (feedbackMsg) feedbackMsg.classList.remove('hidden');

            setTimeout(() => {
              copyBtn.textContent = originalText;
              copyBtn.classList.remove('btn-success');
              if (feedbackMsg) feedbackMsg.classList.add('hidden');
            }, 2000);
          });
        }

        // Share to Feed action
        if (shareFeedBtn) {
          shareFeedBtn.addEventListener('click', () => {
            const quoteText = quoteInput ? quoteInput.value.trim() : '';
            try {
              state.sharePost(post.id, { type: 'feed', quote: quoteText });
              const updated = state.getPostById(post.id);
              const countSpan = card.querySelector(`#counter-shares-${post.id}`);
              if (countSpan && updated) {
                countSpan.textContent = `${updated.sharesCount || 0} shares`;
              }
              shareFeedBtn.textContent = 'Shared to Feed!';
              shareFeedBtn.classList.add('btn-success');
              setTimeout(() => modal.close(), 600);
            } catch (err) {
              console.error('Share to feed error:', err);
            }
          });
        }

        // Share to Study Group action
        if (shareGroupBtn && groupSelect) {
          shareGroupBtn.addEventListener('click', () => {
            const selectedGroupId = groupSelect.value;
            if (!selectedGroupId) return;
            const quoteText = quoteInput ? quoteInput.value.trim() : '';
            try {
              state.sharePost(post.id, { type: 'group', groupId: selectedGroupId, quote: quoteText });
              const updated = state.getPostById(post.id);
              const countSpan = card.querySelector(`#counter-shares-${post.id}`);
              if (countSpan && updated) {
                countSpan.textContent = `${updated.sharesCount || 0} shares`;
              }
              shareGroupBtn.textContent = 'Shared to Group!';
              shareGroupBtn.classList.add('btn-success');
              setTimeout(() => modal.close(), 600);
            } catch (err) {
              console.error('Share to group error:', err);
            }
          });
        }
      }, 50);
    });
  }
}

/**
 * Dynamically refreshes post reaction summary bar and reaction button active state
 * @param {HTMLElement} card
 * @param {string} postId
 */
function refreshPostReactions(card, postId) {
  const post = state.getPostById(postId);
  if (!post) return;

  const currentUser = state.getCurrentUser();
  const currentUserId = currentUser ? currentUser.id : 'u1';
  const reactions = post.reactions || { like: [], heart: [], celebrate: [], idea: [], thinking: [] };

  const summaryContainer = card.querySelector('.reactions-summary-left');
  if (summaryContainer) {
    summaryContainer.innerHTML = renderReactionChipsHtml(reactions);
  }

  const activeReactionKey = getUserActiveReaction(reactions, currentUserId);
  const isReacted = Boolean(activeReactionKey);
  const activeMeta = activeReactionKey ? REACTION_META[activeReactionKey] : REACTION_META.like;

  const reactionBtn = card.querySelector(`#btnReaction-${postId}`);
  if (reactionBtn) {
    reactionBtn.classList.toggle('active', isReacted);
    reactionBtn.dataset.activeReaction = activeReactionKey || '';
    reactionBtn.setAttribute('aria-label', isReacted ? `${activeMeta.label} reaction active` : 'React to post');
    const iconWrap = reactionBtn.querySelector('.reaction-btn-icon');
    if (iconWrap) iconWrap.innerHTML = getReactionSvg(activeReactionKey || 'like', 16, isReacted);
    const label = reactionBtn.querySelector('.reaction-btn-label');
    if (label) label.textContent = activeMeta.label;
  }

  const popover = card.querySelector(`#reactionPopover-${postId}`);
  if (popover) {
    popover.querySelectorAll('.reaction-picker-btn').forEach((btn) => {
      const key = btn.dataset.reaction || 'like';
      const selected = activeReactionKey === key;
      btn.classList.toggle('is-selected', selected);
      btn.innerHTML = getReactionSvg(key, 17, selected);
    });
  }
}
