/**
 * CampusConnect — Editorial Top Command Bar (v4.0.0)
 * js/components/navbar.js
 */

import { state } from '../store/state.js';
import { apiClient } from '../services/apiClient.js';
import { openSecurityCenterModal } from './securityModal.js';
import { openAdminConsoleModal } from './adminModal.js';
import { openOpportunitiesModal } from './opportunitiesModal.js';
import { openCommandPalette, bindCommandPaletteShortcut } from './commandPalette.js';
import { resolveUserAvatar } from '../utils/avatar.js';
import { initDesktopRailDrawers, bindNavbarRailTriggers, hasRightRailOnPage, getRightRailLabel } from './railDrawers.js';

let activeNavbarMount = null;
let activeNavbarOptions = {};
let navbarGlobalListenersAttached = false;
let navbarStateSubsAttached = false;
let searchDebounceTimer = null;

function escapeHtml(str) {
  if (str === null || str === undefined) return '';
  return String(str)
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;');
}

function resolveAsset(path, base = '') {
  if (!path) return `${base}assets/images/avatar-1.svg`;
  if (/^(https?:|data:|\/|\.\.)/i.test(path)) return path;
  return `${base}${path}`;
}

function detectSectionLabel() {
  if (typeof window === 'undefined') return 'showcase';
  const p = window.location.pathname.toLowerCase();
  if (p.includes('friends.html')) return 'directory';
  if (p.includes('groups.html')) return 'cohorts';
  if (p.includes('marketplace.html')) return 'exchange';
  if (p.includes('checkout.html')) return 'billing';
  if (p.includes('chat.html')) return 'messages';
  if (p.includes('profile.html')) return 'profile';
  if (p.includes('ads-manager.html')) return 'campaigns';
  return 'showcase';
}

function ensureNavbarGlobalListeners() {
  if (navbarGlobalListenersAttached) return;
  if (typeof document === 'undefined' || typeof document.addEventListener !== 'function') return;
  navbarGlobalListenersAttached = true;

  document.addEventListener('click', (e) => {
    const searchForm = document.getElementById('navbarSearchForm');
    const searchDropdown = document.getElementById('navbarSearchDropdown');
    if (searchDropdown && (!searchForm || !searchForm.contains(e.target))) {
      searchDropdown.classList.add('hidden');
    }

    const notifWrap = document.getElementById('notifDropdownWrap');
    const notifPanel = document.getElementById('notifPopover');
    if (notifPanel && (!notifWrap || !notifWrap.contains(e.target))) {
      notifPanel.classList.add('hidden');
    }

    const dropdownParent = document.getElementById('userProfileDropdown');
    const userBtn = document.getElementById('userMenuBtn');
    if (dropdownParent && !dropdownParent.contains(e.target)) {
      dropdownParent.classList.remove('open');
      if (userBtn) userBtn.setAttribute('aria-expanded', 'false');
    }
  });

  document.addEventListener('keydown', (e) => {
    if (e.key !== 'Escape') return;
    document.getElementById('navbarSearchDropdown')?.classList.add('hidden');
    document.getElementById('notifPopover')?.classList.add('hidden');
    document.getElementById('navbarSearchForm')?.classList.remove('mobile-search-open');
    const dropdownParent = document.getElementById('userProfileDropdown');
    const userBtn = document.getElementById('userMenuBtn');
    if (dropdownParent && dropdownParent.classList.contains('open')) {
      dropdownParent.classList.remove('open');
      if (userBtn) userBtn.setAttribute('aria-expanded', 'false');
    }
  });
}

function ensureNavbarStateSubscriptions() {
  if (navbarStateSubsAttached || typeof state.subscribe !== 'function') return;
  navbarStateSubsAttached = true;

  const rerenderMounted = () => {
    if (!activeNavbarMount) return;
    renderNavbar(activeNavbarMount, activeNavbarOptions);
  };

  state.subscribe('friendRequests:updated', rerenderMounted);
  state.subscribe('conversations:updated', rerenderMounted);
  state.subscribe('notifications:updated', rerenderMounted);
  state.subscribe('auth:changed', rerenderMounted);
  state.subscribe('backend:status', (status) => {
    const badge = typeof document !== 'undefined' ? document.getElementById('backendStatusBadge') : null;
    if (!badge) return;
    const connected = Boolean(status && status.connected);
    const realtime = Boolean((status && status.realtime) || state.realtimeConnected);
    badge.className = `ed-api-pill ${connected ? 'is-live' : ''}`;
    badge.textContent = connected ? (realtime ? '.NET 10 · Live' : '.NET 10 API') : 'Local Mode';
    badge.title = connected
      ? (realtime ? 'Real-time updates active (SSE connected)' : 'Connected to ASP.NET Core (.NET 10) REST API')
      : 'Offline LocalStorage Mode';
  });

  state.subscribe('notification:new', (notif) => {
    if (!notif || typeof document === 'undefined' || !document.body) return;
    showLiveNotificationToast(notif);
  });
}

function showLiveNotificationToast(notif) {
  let stack = document.getElementById('ccLiveToastStack');
  if (!stack) {
    stack = document.createElement('div');
    stack.id = 'ccLiveToastStack';
    stack.style.cssText = 'position:fixed;bottom:20px;right:20px;z-index:9999;display:flex;flex-direction:column;gap:8px;max-width:340px;pointer-events:none;';
    document.body.appendChild(stack);
  }

  const toast = document.createElement('a');
  const base = getBasePath();
  const targetLink = notif.link && !/^(https?:|\/)/i.test(notif.link) ? `${base}${notif.link}` : (notif.link || `${base}index.html`);
  toast.href = targetLink;
  toast.style.cssText = 'pointer-events:auto;display:flex;align-items:flex-start;gap:10px;padding:12px 14px;border-radius:10px;background:var(--bg-surface,#18181b);color:var(--text-primary,#f4f4f5);border:1px solid var(--border-color,#27272a);box-shadow:0 8px 24px rgba(0,0,0,0.28);text-decoration:none;font-size:13px;line-height:1.4;opacity:0;transform:translateY(8px);transition:opacity 0.2s ease,transform 0.2s ease;';
  toast.innerHTML = `
    <span style="width:8px;height:8px;border-radius:50%;background:var(--color-primary,#e11d48);margin-top:5px;flex-shrink:0;"></span>
    <span style="flex:1;"><strong>${escapeHtml(notif.actorName || 'Someone')}</strong> ${escapeHtml(notif.message || 'sent an update.')}</span>
  `;

  stack.appendChild(toast);
  requestAnimationFrame(() => {
    toast.style.opacity = '1';
    toast.style.transform = 'translateY(0)';
  });

  setTimeout(() => {
    toast.style.opacity = '0';
    toast.style.transform = 'translateY(8px)';
    setTimeout(() => { toast.remove(); }, 250);
  }, 5000);
}

export function getBasePath() {
  if (typeof window === 'undefined') return '';
  return window.location.pathname.includes('/pages/') ? '../' : '';
}

export function initTheme() {
  if (typeof window === 'undefined') return 'dark';
  let saved = null;
  try { saved = localStorage.getItem('editorial_theme_v4'); } catch (e) {}
  const theme = (saved === 'light' || saved === 'dark') ? saved : 'dark';
  document.documentElement.setAttribute('data-theme', theme);
  return theme;
}

export function toggleTheme() {
  const current = document.documentElement.getAttribute('data-theme') || 'dark';
  const next = current === 'dark' ? 'light' : 'dark';
  document.documentElement.setAttribute('data-theme', next);
  try {
    localStorage.setItem('editorial_theme_v4', next);
    localStorage.setItem('theme', next);
  } catch (e) {}
  return next;
}

function renderNotifItemsHtml(notifications) {
  if (!notifications || notifications.length === 0) {
    return `<div class="notif-empty font-xs text-muted">All caught up. No unread activity.</div>`;
  }
  return notifications.slice(0, 8).map((n) => `
    <a href="#" class="notif-item ${n.isRead ? '' : 'unread'}" data-nid="${escapeHtml(n.id)}" data-link="${escapeHtml(n.link || 'index.html')}">
      <span class="notif-dot"></span>
      <div class="notif-copy">
        <div class="font-xs"><strong>${escapeHtml(n.actorName || 'Member')}</strong> ${escapeHtml(n.message)}</div>
        <div class="font-xs text-muted font-mono">${escapeHtml(new Date(n.createdAt).toLocaleDateString())}</div>
      </div>
    </a>
  `).join('');
}

export function renderNavbar(mountElement, options = {}) {
  if (!mountElement) return;
  activeNavbarMount = mountElement;
  activeNavbarOptions = { ...options };

  const base = options.basePath !== undefined ? options.basePath : getBasePath();
  const currentUser = state.getCurrentUser();
  const currentTheme = (typeof document !== 'undefined' && document.documentElement.getAttribute('data-theme')) || 'dark';
  const sectionLabel = detectSectionLabel();

  const notifications = typeof state.getNotifications === 'function' ? state.getNotifications() : [];
  const unreadNotifs = notifications.filter((n) => !n.isRead).length;
  const totalAlerts = unreadNotifs;

  const safeName = escapeHtml(currentUser ? currentUser.name : 'Student Scholar');
  const safeHeadline = escapeHtml(currentUser ? (currentUser.headline || currentUser.major) : 'Computer Science');
  const safeStudentId = escapeHtml(currentUser ? currentUser.studentId : 'PU-2023-CS042');
  const safeAvatar = escapeHtml(resolveUserAvatar(currentUser ? currentUser.avatar : '', currentUser ? currentUser.name : 'Student Scholar', base));
  const rightRailExists = hasRightRailOnPage();
  const rightRailLabel = escapeHtml(getRightRailLabel());

  mountElement.innerHTML = `
    <header class="navbar ed-topbar" role="banner">
      <div class="ed-topbar-inner">
        <!-- Left: Drawer Toggle + Editorial Masthead -->
        <div class="ed-topbar-left">
          <button class="navbar-toggle-btn show-mobile" id="navDrawerBtn" aria-label="Open Navigation Drawer">
            <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8">
              <line x1="4" x2="20" y1="7" y2="7"></line>
              <line x1="4" x2="20" y1="12" y2="12"></line>
              <line x1="4" x2="20" y1="17" y2="17"></line>
            </svg>
          </button>
          <button type="button" class="ed-rail-hamburger ed-rail-hamburger--left" id="leftRailToggleBtn" aria-label="Toggle Profile and Workspace Panel" aria-expanded="false" aria-pressed="false" title="Hover to glide in · Click to keep Profile open">
            <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" aria-hidden="true">
              <line x1="4" x2="20" y1="7" y2="7"></line>
              <line x1="4" x2="20" y1="12" y2="12"></line>
              <line x1="4" x2="20" y1="17" y2="17"></line>
            </svg>
            <span class="ed-rail-hamburger-label">Profile</span>
            <span class="ed-rail-pin-dot" aria-hidden="true"></span>
          </button>
          <a href="${base}index.html" class="ed-brand" aria-label="CampusConnect Home">
            <span class="ed-brand-dot" aria-hidden="true"></span>
            <span class="ed-brand-name">CampusConnect</span>
            <span class="ed-brand-crumb hide-mobile">/ ${escapeHtml(sectionLabel)}</span>
          </a>
        </div>

        <!-- Center: Clean Top Command Bar with ⌘K Trigger -->
        <form class="navbar-search ed-cmd-bar" id="navbarSearchForm" role="search">
          <div class="ed-cmd-input-wrap">
            <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" class="ed-cmd-icon">
              <circle cx="11" cy="11" r="8"></circle><path d="m21 21-4.3-4.3"></path>
            </svg>
            <input
              type="search"
              class="ed-cmd-input"
              id="globalSearchInput"
              placeholder="Search scholars, CS-501, opportunities..."
              aria-label="Search CampusConnect"
              autocomplete="off"
            />
            <button type="button" class="cmd-k-badge" id="cmdKTriggerBtn" aria-label="Open Quick Command Palette" title="Command Palette (⌘K)">&#8984;K</button>
          </div>
          <div class="navbar-search-dropdown hidden" id="navbarSearchDropdown" role="listbox" aria-label="Search suggestions"></div>
        </form>

        <!-- Right: Quiet Utility Controls -->
        <div class="ed-topbar-right">
          <button type="button" class="btn btn-ghost btn-icon show-mobile" id="mobileSearchToggleBtn" aria-label="Search">
            <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8">
              <circle cx="11" cy="11" r="8"></circle><path d="m21 21-4.3-4.3"></path>
            </svg>
          </button>

          <a href="${base}api/docs" target="_blank" rel="noopener" id="backendStatusBadge" class="ed-api-pill hide-tablet ${state.backendConnected ? 'is-live' : ''}" title="${state.backendConnected ? 'Connected to ASP.NET Core (.NET 10) REST API' : 'Offline LocalStorage Mode'}">
            ${state.backendConnected ? '.NET 10 Live' : 'Local Mode'}
          </a>

          <!-- Notifications Bell -->
          <div class="dropdown" id="notifDropdownWrap">
            <button type="button" class="btn btn-ghost btn-icon ed-bell-btn" id="notifBellBtn" aria-label="Notifications" title="Notifications">
              <svg width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8">
                <path d="M6 8a6 6 0 0 1 12 0c0 7 3 9 3 9H3s3-2 3-9"></path>
                <path d="M10.3 21a1.94 1.94 0 0 0 3.4 0"></path>
              </svg>
              ${totalAlerts > 0 ? `<span class="nav-badge" id="notifBadge">${totalAlerts}</span>` : ''}
            </button>
            <div class="notif-popover hidden" id="notifPopover" role="menu">
              <div class="notif-popover-head">
                <span class="ed-notif-title">Activity</span>
                <button type="button" class="btn btn-ghost btn-xs" id="notifMarkAllBtn">Mark all read</button>
              </div>
              <div class="notif-popover-list" id="notifPopoverList">
                ${renderNotifItemsHtml(notifications)}
              </div>
            </div>
          </div>

          <!-- Theme Switcher -->
          <button type="button" class="btn btn-ghost btn-icon" id="themeToggleBtn" aria-label="Toggle Light and Dark Mode" title="Toggle theme">
            <span class="theme-icon-container">
              ${currentTheme === 'dark'
                ? `<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8">
                    <circle cx="12" cy="12" r="4"></circle>
                    <path d="M12 2v2M12 20v2M4.93 4.93l1.41 1.41M17.66 17.66l1.41 1.41M2 12h2M20 12h2M6.34 17.66l-1.41 1.41M19.07 4.93l-1.41 1.41"></path>
                  </svg>`
                : `<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8">
                    <path d="M12 3a6 6 0 0 0 9 9 9 9 0 1 1-9-9Z"></path>
                  </svg>`}
            </span>
          </button>

          <!-- User Monogram Menu -->
          <div class="dropdown" id="userProfileDropdown">
            <button type="button" class="ed-user-btn" id="userMenuBtn" aria-expanded="false" aria-haspopup="true" aria-label="User Profile Menu">
              <span class="avatar avatar-xs">
                <img src="${safeAvatar}" alt="${safeName}" />
                <span class="avatar-status online"></span>
              </span>
            </button>
            <div class="dropdown-menu ed-user-menu" id="userMenuDropdown" role="menu">
              <div class="ed-user-header">
                <span class="avatar avatar-md"><img src="${safeAvatar}" alt="${safeName}" /></span>
                <div class="flex-col" style="min-width:0;">
                  <strong class="font-sm">${safeName}</strong>
                  <span class="font-xs text-secondary">${safeHeadline}</span>
                  <span class="font-mono text-muted" style="font-size:0.65rem; margin-top:2px;">${safeStudentId}</span>
                </div>
              </div>
              <div class="dropdown-divider"></div>
              <a href="${base}pages/profile.html" class="dropdown-item" role="menuitem"><span>Scholar Profile</span></a>
              <button type="button" class="dropdown-item" id="menuSecurityBtn" role="menuitem"><span>Security &amp; 2FA Center</span></button>
              ${currentUser && (currentUser.role === 'Admin' || currentUser.role === 'Faculty')
                ? `<button type="button" class="dropdown-item" id="menuAdminBtn" role="menuitem"><span>Admin &amp; Moderation</span></button>`
                : ''}
              <button type="button" class="dropdown-item" id="menuOpportunitiesBtn" role="menuitem"><span>Opportunities Board</span></button>
              <a href="${base}index.html?filter=saved" class="dropdown-item" role="menuitem"><span>Saved Artifacts</span></a>
              <a href="${base}pages/ads-manager.html" class="dropdown-item" role="menuitem"><span>Campaigns</span></a>
              <a href="${base}pages/checkout.html" class="dropdown-item" role="menuitem"><span>Billing &amp; Orders</span></a>
              <div class="dropdown-divider"></div>
              <a href="${base}pages/auth.html" class="dropdown-item" role="menuitem"><span>Switch Account</span></a>
              <button type="button" class="dropdown-item text-danger" id="logoutBtn" role="menuitem"><span>Sign Out</span></button>
            </div>
          </div>

          <button type="button" class="ed-rail-hamburger ed-rail-hamburger--right ${rightRailExists ? '' : 'hidden'}" id="rightRailToggleBtn" aria-label="Toggle ${rightRailLabel} Panel" aria-expanded="false" aria-pressed="false" title="Hover to glide in · Click to keep ${rightRailLabel} open">
            <span class="ed-rail-opp-dot" aria-hidden="true"></span>
            <span class="ed-rail-hamburger-label">${rightRailLabel}</span>
            <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" aria-hidden="true">
              <line x1="4" x2="20" y1="7" y2="7"></line>
              <line x1="4" x2="20" y1="12" y2="12"></line>
              <line x1="4" x2="20" y1="17" y2="17"></line>
            </svg>
          </button>
        </div>
      </div>
    </header>
  `;

  attachNavbarStyles();
  attachNavbarListeners(mountElement, base);
  ensureNavbarGlobalListeners();
  ensureNavbarStateSubscriptions();
  bindCommandPaletteShortcut(base);
}

function renderSearchResults(searchDropdown, q, base, data) {
  const users = data.users || [];
  const posts = data.posts || [];
  const groups = data.groups || [];
  const marketplace = data.marketplace || [];
  const opportunities = data.opportunities || [];
  const total = users.length + posts.length + groups.length + marketplace.length + opportunities.length;

  if (total === 0) {
    searchDropdown.innerHTML = `
      <div class="search-dropdown-empty">No matches for "${escapeHtml(q)}"</div>
      <a href="${base}pages/friends.html?q=${encodeURIComponent(q)}" class="search-dropdown-footer">Search directory &rarr;</a>
    `;
    return;
  }

  let html = '';
  if (users.length > 0) {
    html += `<div class="search-cat-label">Scholars</div>`;
    html += users.slice(0, 4).map((u) => `
      <a href="${base}pages/profile.html?userId=${encodeURIComponent(u.id)}" class="search-dropdown-item" role="option">
        <span class="avatar avatar-xs"><img src="${escapeHtml(resolveUserAvatar(u.avatar, u.name, base))}" alt="${escapeHtml(u.name)}" /></span>
        <div class="search-dropdown-meta">
          <span class="search-dropdown-name">${escapeHtml(u.name)}</span>
          <span class="search-dropdown-sub">${escapeHtml(u.headline || u.major || '')}</span>
        </div>
      </a>
    `).join('');
  }
  if (posts.length > 0) {
    html += `<div class="search-cat-label">Coursework</div>`;
    html += posts.slice(0, 3).map((p) => `
      <a href="${base}index.html?filter=${encodeURIComponent(p.courseCode || '')}" class="search-dropdown-item" role="option">
        <span class="badge badge-course">${escapeHtml(p.courseCode || 'POST')}</span>
        <div class="search-dropdown-meta">
          <span class="search-dropdown-name">${escapeHtml(p.title || 'Coursework Post')}</span>
        </div>
      </a>
    `).join('');
  }
  if (groups.length > 0) {
    html += `<div class="search-cat-label">Cohorts</div>`;
    html += groups.slice(0, 2).map((g) => `
      <a href="${base}pages/groups.html" class="search-dropdown-item" role="option">
        <span class="badge">${escapeHtml(g.code || 'GRP')}</span>
        <div class="search-dropdown-meta">
          <span class="search-dropdown-name">${escapeHtml(g.name)}</span>
        </div>
      </a>
    `).join('');
  }
  if (opportunities.length > 0) {
    html += `<div class="search-cat-label">Opportunities</div>`;
    html += opportunities.slice(0, 2).map((o) => `
      <a href="#" class="search-dropdown-item search-opp-trigger" role="option">
        <span class="badge badge-primary">${escapeHtml(o.type || 'Role')}</span>
        <div class="search-dropdown-meta">
          <span class="search-dropdown-name">${escapeHtml(o.title)}</span>
          <span class="search-dropdown-sub">${escapeHtml(o.organization)}</span>
        </div>
      </a>
    `).join('');
  }
  if (marketplace.length > 0) {
    html += `<div class="search-cat-label">Exchange</div>`;
    html += marketplace.slice(0, 2).map((m) => `
      <a href="${base}pages/marketplace.html" class="search-dropdown-item" role="option">
        <span class="badge">$${escapeHtml(m.price)}</span>
        <div class="search-dropdown-meta">
          <span class="search-dropdown-name">${escapeHtml(m.title)}</span>
        </div>
      </a>
    `).join('');
  }
  html += `<a href="${base}pages/friends.html?q=${encodeURIComponent(q)}" class="search-dropdown-footer">See all results for "${escapeHtml(q)}" &rarr;</a>`;
  searchDropdown.innerHTML = html;
  searchDropdown.querySelectorAll('.search-opp-trigger').forEach((el) => {
    el.addEventListener('click', (ev) => {
      ev.preventDefault();
      searchDropdown.classList.add('hidden');
      openOpportunitiesModal('browse');
    });
  });
}

function attachNavbarListeners(mountElement, base) {
  initDesktopRailDrawers();
  bindNavbarRailTriggers(mountElement);

  mountElement.querySelector('#navDrawerBtn')?.addEventListener('click', () => {
    document.body.classList.toggle('drawer-open');
  });

  mountElement.querySelector('#cmdKTriggerBtn')?.addEventListener('click', () => {
    openCommandPalette(base);
  });

  mountElement.querySelector('#mobileSearchToggleBtn')?.addEventListener('click', () => {
    const form = mountElement.querySelector('#navbarSearchForm');
    form?.classList.toggle('mobile-search-open');
    if (form?.classList.contains('mobile-search-open')) {
      mountElement.querySelector('#globalSearchInput')?.focus();
    }
  });

  const themeBtn = mountElement.querySelector('#themeToggleBtn');
  themeBtn?.addEventListener('click', () => {
    const newTheme = toggleTheme();
    const iconContainer = themeBtn.querySelector('.theme-icon-container');
    if (iconContainer) {
      iconContainer.innerHTML = newTheme === 'dark'
        ? `<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"><circle cx="12" cy="12" r="4"></circle><path d="M12 2v2M12 20v2M4.93 4.93l1.41 1.41M17.66 17.66l1.41 1.41M2 12h2M20 12h2M6.34 17.66l-1.41 1.41M19.07 4.93l-1.41 1.41"></path></svg>`
        : `<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"><path d="M12 3a6 6 0 0 0 9 9 9 9 0 1 1-9-9Z"></path></svg>`;
    }
  });

  const notifBtn = mountElement.querySelector('#notifBellBtn');
  const notifPopover = mountElement.querySelector('#notifPopover');
  notifBtn?.addEventListener('click', (e) => {
    e.stopPropagation();
    document.getElementById('userProfileDropdown')?.classList.remove('open');
    notifPopover?.classList.toggle('hidden');
  });
  mountElement.querySelector('#notifMarkAllBtn')?.addEventListener('click', (e) => {
    e.stopPropagation();
    state.markAllNotificationsRead();
  });
  mountElement.querySelectorAll('.notif-item').forEach((item) => {
    item.addEventListener('click', (e) => {
      e.preventDefault();
      const nid = item.getAttribute('data-nid');
      const link = item.getAttribute('data-link') || 'index.html';
      if (nid) state.markNotificationRead(nid);
      window.location.href = `${base}${link}`;
    });
  });

  const searchForm = mountElement.querySelector('#navbarSearchForm');
  const searchInput = mountElement.querySelector('#globalSearchInput');
  const searchDropdown = mountElement.querySelector('#navbarSearchDropdown');
  if (searchForm && searchInput) {
    searchForm.addEventListener('submit', (e) => {
      e.preventDefault();
      const query = searchInput.value.trim();
      if (query) window.location.href = `${base}pages/friends.html?q=${encodeURIComponent(query)}`;
    });

    if (searchDropdown) {
      searchInput.addEventListener('input', () => {
        const q = searchInput.value.trim();
        clearTimeout(searchDebounceTimer);
        if (!q) {
          searchDropdown.classList.add('hidden');
          searchDropdown.innerHTML = '';
          return;
        }
        searchDebounceTimer = setTimeout(async () => {
          if (state.backendConnected && apiClient && typeof apiClient.search === 'function') {
            const res = await apiClient.search(q);
            if (res && res.ok && res.data) {
              renderSearchResults(searchDropdown, q, base, res.data);
              searchDropdown.classList.remove('hidden');
              return;
            }
          }
          const ql = q.toLowerCase();
          const localData = {
            users: (state.data.users || []).filter((u) => (u.name || '').toLowerCase().includes(ql) || (u.major || '').toLowerCase().includes(ql)),
            posts: (state.data.posts || []).filter((p) => (p.title || '').toLowerCase().includes(ql) || (p.courseCode || '').toLowerCase().includes(ql)),
            groups: (state.data.groups || []).filter((g) => (g.name || '').toLowerCase().includes(ql)),
            marketplace: (state.data.marketplace || []).filter((m) => (m.title || '').toLowerCase().includes(ql)),
            opportunities: (state.data.opportunities || []).filter((o) => (o.title || '').toLowerCase().includes(ql) || (o.organization || '').toLowerCase().includes(ql))
          };
          renderSearchResults(searchDropdown, q, base, localData);
          searchDropdown.classList.remove('hidden');
        }, 160);
      });
    }
  }

  const userBtn = mountElement.querySelector('#userMenuBtn');
  const dropdownParent = mountElement.querySelector('#userProfileDropdown');
  userBtn?.addEventListener('click', (e) => {
    e.stopPropagation();
    document.getElementById('notifPopover')?.classList.add('hidden');
    dropdownParent?.classList.toggle('open');
    userBtn.setAttribute('aria-expanded', dropdownParent?.classList.contains('open') ? 'true' : 'false');
  });

  mountElement.querySelector('#menuSecurityBtn')?.addEventListener('click', () => {
    dropdownParent?.classList.remove('open');
    openSecurityCenterModal('mfa');
  });
  mountElement.querySelector('#menuAdminBtn')?.addEventListener('click', () => {
    dropdownParent?.classList.remove('open');
    openAdminConsoleModal('analytics');
  });
  mountElement.querySelector('#menuOpportunitiesBtn')?.addEventListener('click', () => {
    dropdownParent?.classList.remove('open');
    openOpportunitiesModal('browse');
  });
  mountElement.querySelector('#logoutBtn')?.addEventListener('click', () => {
    state.logout();
    window.location.href = `${base}pages/auth.html`;
  });
}

function attachNavbarStyles() {
  if (typeof document === 'undefined' || document.getElementById('navbar-inline-styles')) return;
  const style = document.createElement('style');
  style.id = 'navbar-inline-styles';
  style.textContent = `
    .ed-topbar {
      width: 100%;
      height: var(--navbar-height);
      background-color: rgba(13, 12, 11, 0.86);
      border-bottom: 1px solid var(--border-color);
      backdrop-filter: blur(14px);
      -webkit-backdrop-filter: blur(14px);
    }
    [data-theme="light"] .ed-topbar { background-color: rgba(244, 240, 232, 0.88); }
    .ed-topbar-inner {
      display: flex; align-items: center; justify-content: space-between; gap: 16px;
      height: 100%; max-width: var(--max-content-width); margin: 0 auto; padding: 0 var(--space-5);
    }
    .ed-topbar-left { display: flex; align-items: center; gap: 10px; min-width: 0; flex-shrink: 0; }
    .navbar-toggle-btn { display: flex; align-items: center; justify-content: center; width: 36px; height: 36px; color: var(--text-primary); border-radius: var(--radius-md); background: none; border: none; cursor: pointer; }
    .navbar-toggle-btn:hover { background: var(--bg-surface-hover); }

    /* Desktop Left & Right Rail Hamburger Buttons (hover-peek + click-to-pin) */
    .ed-rail-hamburger {
      display: inline-flex; align-items: center; gap: 7px; height: 32px; padding: 0 10px;
      background-color: var(--bg-surface); border: 1px solid var(--border-color);
      border-radius: var(--radius-md); color: var(--text-secondary); cursor: pointer;
      font-family: var(--font-mono); font-size: 0.68rem; font-weight: 500; letter-spacing: 0.02em;
      white-space: nowrap; flex-shrink: 0;
      transition: background-color var(--transition-fast), border-color var(--transition-fast), color var(--transition-fast), box-shadow var(--transition-fast);
    }
    .ed-rail-hamburger svg { flex-shrink: 0; }
    .ed-rail-hamburger:hover,
    .ed-rail-hamburger.is-open {
      background-color: var(--bg-surface-hover); border-color: var(--border-color-strong); color: var(--text-primary);
    }
    .ed-rail-hamburger.is-pinned {
      background-color: rgba(255, 77, 45, 0.12);
      border-color: rgba(255, 77, 45, 0.45);
      color: var(--text-primary);
    }
    .ed-rail-hamburger.is-pinned svg { color: var(--color-primary); }
    .ed-rail-pin-dot,
    .ed-rail-opp-dot {
      width: 5px; height: 5px; border-radius: 50%; flex-shrink: 0;
      background-color: var(--text-muted); transition: background-color var(--transition-fast), box-shadow var(--transition-fast);
    }
    .ed-rail-opp-dot { background-color: var(--color-primary); box-shadow: 0 0 0 2px rgba(255, 77, 45, 0.18); }
    .ed-rail-hamburger.is-pinned .ed-rail-pin-dot,
    .ed-rail-hamburger.is-pinned .ed-rail-opp-dot {
      background-color: var(--color-primary); box-shadow: 0 0 0 3px rgba(255, 77, 45, 0.24);
    }
    .ed-rail-hamburger--right { margin-left: 4px; }
    @media (min-width: 1025px) {
      .ed-topbar-inner { max-width: 100%; padding: 0 16px; }
    }
    @media (max-width: 1024px) {
      .ed-rail-hamburger { display: none !important; }
    }

    .ed-brand { display: inline-flex; align-items: center; gap: 9px; text-decoration: none; color: var(--text-primary); }
    .ed-brand-dot { width: 8px; height: 8px; border-radius: 2px; background: var(--color-primary); box-shadow: 0 0 0 3px rgba(255, 77, 45, 0.16); flex-shrink: 0; }
    .ed-brand-name { font-family: var(--font-serif); font-size: 1.38rem; font-weight: 400; letter-spacing: -0.02em; line-height: 1; }
    .ed-brand-crumb { font-family: var(--font-mono); font-size: 0.7rem; color: var(--text-muted); letter-spacing: 0.02em; }

    /* Clean Top Command Bar */
    .ed-cmd-bar { position: relative; flex: 1; max-width: 440px; min-width: 0; }
    .ed-cmd-input-wrap {
      display: flex; align-items: center; gap: 8px; height: 34px; padding: 0 6px 0 11px;
      background-color: var(--bg-surface); border: 1px solid var(--border-color);
      border-radius: var(--radius-md); transition: border-color var(--transition-fast), box-shadow var(--transition-fast);
    }
    .ed-cmd-input-wrap:focus-within { border-color: var(--border-color-strong); box-shadow: 0 0 0 2px rgba(255, 77, 45, 0.14); }
    .ed-cmd-icon { color: var(--text-muted); flex-shrink: 0; }
    .ed-cmd-input {
      flex: 1; min-width: 0; background: transparent; border: none; outline: none;
      font-family: var(--font-sans); font-size: 0.8rem; color: var(--text-primary);
    }
    .ed-cmd-input::placeholder { color: var(--text-muted); }
    .cmd-k-badge {
      font-family: var(--font-mono); font-size: 0.65rem; font-weight: 500;
      color: var(--text-secondary); background: rgba(244, 240, 232, 0.05);
      border: 1px solid var(--border-color); border-radius: 4px;
      padding: 2px 6px; cursor: pointer; flex-shrink: 0;
      transition: color var(--transition-fast), border-color var(--transition-fast);
    }
    .cmd-k-badge:hover { color: var(--text-primary); border-color: var(--color-primary); }

    .navbar-search-dropdown {
      position: absolute; top: calc(100% + 6px); left: 0; right: 0; min-width: 280px;
      background: var(--bg-surface); border: 1px solid var(--border-color-strong);
      border-radius: var(--radius-lg); box-shadow: var(--shadow-lg);
      z-index: var(--z-index-dropdown); overflow: hidden; max-height: 400px; overflow-y: auto;
    }
    .search-cat-label { padding: 8px 12px 3px; font-family: var(--font-mono); font-size: 0.62rem; font-weight: 500; text-transform: uppercase; letter-spacing: 0.08em; color: var(--text-muted); }
    .search-dropdown-item { display: flex; align-items: center; gap: 10px; padding: 8px 12px; text-decoration: none; color: var(--text-primary); border-bottom: 1px solid var(--border-color-light); }
    .search-dropdown-item:hover { background: var(--bg-surface-hover); }
    .search-dropdown-meta { display: flex; flex-direction: column; min-width: 0; }
    .search-dropdown-name { font-size: 0.8rem; font-weight: 500; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .search-dropdown-sub { font-size: 0.7rem; color: var(--text-muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .search-dropdown-empty { padding: 14px; font-size: 0.78rem; color: var(--text-muted); text-align: center; }
    .search-dropdown-footer { display: block; padding: 8px 12px; text-align: center; font-family: var(--font-mono); font-size: 0.7rem; color: var(--color-primary); text-decoration: none; background: var(--bg-surface-subtle); }

    .ed-topbar-right { display: flex; align-items: center; gap: 6px; flex-shrink: 0; }
    .ed-api-pill {
      display: inline-flex; align-items: center; gap: 6px; height: 24px; padding: 0 8px;
      border-radius: 5px; border: 1px solid var(--border-color);
      font-family: var(--font-mono); font-size: 0.64rem; color: var(--text-muted); text-decoration: none;
    }
    .ed-api-pill::before { content: ''; width: 5px; height: 5px; border-radius: 50%; background: var(--text-muted); }
    .ed-api-pill.is-live { color: var(--text-secondary); }
    .ed-api-pill.is-live::before { background: var(--color-primary); }

    .ed-bell-btn { position: relative; }
    .nav-badge {
      position: absolute; top: 3px; right: 3px; min-width: 15px; height: 15px;
      padding: 0 3px; border-radius: 99px; background: var(--color-primary);
      color: #FFFFFF; font-family: var(--font-mono); font-size: 0.6rem; font-weight: 600;
      display: inline-flex; align-items: center; justify-content: center; border: 1.5px solid var(--bg-body);
    }

    .ed-user-btn { display: inline-flex; align-items: center; padding: 2px; border-radius: 9px; background: none; border: none; cursor: pointer; }
    .ed-user-menu { min-width: 248px; }
    .ed-user-header { display: flex; align-items: center; gap: 10px; padding: 8px; }

    .notif-popover {
      position: absolute; top: calc(100% + 8px); right: 0; width: 320px; max-width: calc(100vw - 24px);
      background: var(--bg-surface); border: 1px solid var(--border-color-strong);
      border-radius: var(--radius-lg); box-shadow: var(--shadow-lg); z-index: var(--z-index-dropdown); overflow: hidden;
    }
    .notif-popover-head { display: flex; align-items: center; justify-content: space-between; padding: 10px 14px; border-bottom: 1px solid var(--border-color); }
    .ed-notif-title { font-family: var(--font-serif); font-size: 1.2rem; color: var(--text-primary); }
    .notif-popover-list { max-height: 340px; overflow-y: auto; }
    .notif-item { display: flex; align-items: flex-start; gap: 10px; padding: 10px 14px; text-decoration: none; color: var(--text-primary); border-bottom: 1px solid var(--border-color-light); }
    .notif-item:hover { background: var(--bg-surface-hover); }
    .notif-item.unread { background: rgba(255, 77, 45, 0.06); }
    .notif-dot { width: 6px; height: 6px; border-radius: 50%; margin-top: 6px; background: transparent; flex-shrink: 0; }
    .notif-item.unread .notif-dot { background: var(--color-primary); }
    .notif-empty { padding: 22px; text-align: center; }

    @media (max-width: 768px) {
      .ed-topbar-inner { padding: 0 10px; gap: 6px; }
      .ed-cmd-bar { display: none; }
      .ed-cmd-bar.mobile-search-open {
        display: block; position: fixed; top: var(--navbar-height); left: 0; right: 0;
        max-width: none; padding: 8px 12px; background: var(--bg-surface);
        border-bottom: 1px solid var(--border-color); box-shadow: var(--shadow-md); z-index: var(--z-index-dropdown);
      }
      .ed-cmd-bar.mobile-search-open .navbar-search-dropdown { position: static; margin-top: 8px; min-width: 0; }
    }
    @media (max-width: 360px) { .ed-brand-name { font-size: 1.18rem; } }
  `;
  document.head.appendChild(style);
}
