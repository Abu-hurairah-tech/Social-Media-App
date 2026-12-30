/**
 * CampusConnect — LinkedIn-Style Global Responsive Navigation Bar (v3.0.0)
 * js/components/navbar.js
 */

import { state } from '../store/state.js';
import { apiClient } from '../services/apiClient.js';
import { openSecurityCenterModal } from './securityModal.js';
import { openOpportunitiesModal } from './opportunitiesModal.js';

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

function detectActiveNav() {
  if (typeof window === 'undefined') return 'feed';
  const p = window.location.pathname.toLowerCase();
  if (p.includes('friends.html')) return 'friends';
  if (p.includes('groups.html')) return 'groups';
  if (p.includes('marketplace.html') || p.includes('checkout.html')) return 'marketplace';
  if (p.includes('chat.html')) return 'chat';
  if (p.includes('profile.html')) return 'profile';
  if (p.includes('ads-manager.html')) return 'ads';
  return 'feed';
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
    badge.className = `badge ${connected ? 'badge-success' : 'badge-secondary'} badge-xs`;
    badge.textContent = connected ? '.NET API Live' : 'Local Mode';
    badge.title = connected
      ? 'Connected to ASP.NET Core (.NET 10) REST API'
      : 'Offline LocalStorage Mode';
  });
}

export function getBasePath() {
  if (typeof window === 'undefined') return '';
  return window.location.pathname.includes('/pages/') ? '../' : '';
}

export function initTheme() {
  if (typeof window === 'undefined') return 'light';
  const savedTheme = localStorage.getItem('theme') ||
    (window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light');
  document.documentElement.setAttribute('data-theme', savedTheme);
  return savedTheme;
}

export function toggleTheme() {
  const current = document.documentElement.getAttribute('data-theme') || 'light';
  const next = current === 'dark' ? 'light' : 'dark';
  document.documentElement.setAttribute('data-theme', next);
  if (typeof window !== 'undefined') localStorage.setItem('theme', next);
  return next;
}

function renderNotifItemsHtml(notifications) {
  if (!notifications || notifications.length === 0) {
    return `<div class="notif-empty font-xs text-muted">You're all caught up! No notifications yet.</div>`;
  }
  return notifications.slice(0, 8).map((n) => `
    <a href="#" class="notif-item ${n.isRead ? '' : 'unread'}" data-nid="${escapeHtml(n.id)}" data-link="${escapeHtml(n.link || 'index.html')}">
      <span class="notif-dot"></span>
      <div class="notif-copy">
        <div class="font-xs"><strong>${escapeHtml(n.actorName || 'Member')}</strong> ${escapeHtml(n.message)}</div>
        <div class="font-xs text-muted">${escapeHtml(new Date(n.createdAt).toLocaleString())}</div>
      </div>
    </a>
  `).join('');
}

export function renderNavbar(mountElement, options = {}) {
  if (!mountElement) return;
  activeNavbarMount = mountElement;
  activeNavbarOptions = { ...options };

  const base = options.basePath !== undefined ? options.basePath : getBasePath();
  const activeNav = options.activePage || detectActiveNav();
  const currentUser = state.getCurrentUser();
  const currentTheme = (typeof document !== 'undefined' && document.documentElement.getAttribute('data-theme')) || 'light';

  const conversations = state.getConversations();
  const totalUnreadMessages = conversations.reduce((acc, c) => acc + (c.unreadCount || 0), 0);
  const { incoming } = state.getFriendRequests();
  const pendingRequestsCount = incoming ? incoming.length : 0;
  const notifications = typeof state.getNotifications === 'function' ? state.getNotifications() : [];
  const unreadNotifs = notifications.filter((n) => !n.isRead).length;
  const totalAlerts = unreadNotifs;

  const safeName = escapeHtml(currentUser ? currentUser.name : 'Student Scholar');
  const safeHeadline = escapeHtml(currentUser ? (currentUser.headline || currentUser.major) : 'Computer Science');
  const safeStudentId = escapeHtml(currentUser ? currentUser.studentId : 'PU-2023-CS042');
  const safeAvatar = escapeHtml(resolveAsset(currentUser ? currentUser.avatar : '', base));

  mountElement.innerHTML = `
    <header class="navbar li-navbar" role="banner">
      <div class="navbar-container">
        <!-- Left: Brand Crest + Search -->
        <div class="navbar-left">
          <button class="navbar-toggle-btn show-mobile" id="navDrawerBtn" aria-label="Open Navigation Drawer">
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <line x1="4" x2="20" y1="12" y2="12"></line>
              <line x1="4" x2="20" y1="6" y2="6"></line>
              <line x1="4" x2="20" y1="18" y2="18"></line>
            </svg>
          </button>
          <a href="${base}index.html" class="navbar-brand" aria-label="CampusConnect Home">
            <span class="li-logo-mark" aria-hidden="true">CC</span>
            <span class="brand-title hide-tablet">CampusConnect</span>
          </a>
          <form class="navbar-search" id="navbarSearchForm" role="search">
            <div class="input-group">
              <span class="input-group-icon">
                <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.2">
                  <circle cx="11" cy="11" r="8"></circle>
                  <path d="m21 21-4.3-4.3"></path>
                </svg>
              </span>
              <input
                type="search"
                class="form-control navbar-search-input"
                id="globalSearchInput"
                placeholder="Search people, posts, jobs..."
                aria-label="Search CampusConnect"
                autocomplete="off"
              />
            </div>
            <div class="navbar-search-dropdown hidden" id="navbarSearchDropdown" role="listbox" aria-label="Search suggestions"></div>
          </form>
        </div>

        <!-- Center/Right: LinkedIn Icon-over-Label Primary Navigation -->
        <nav class="li-nav-strip hide-mobile" aria-label="Primary navigation">
          <a href="${base}index.html" class="li-nav-item ${activeNav === 'feed' ? 'active' : ''}" title="Home Feed">
            <svg width="20" height="20" viewBox="0 0 24 24" fill="${activeNav === 'feed' ? 'currentColor' : 'none'}" stroke="currentColor" stroke-width="1.9">
              <path d="m3 10 9-7 9 7v10a1 1 0 0 1-1 1h-5v-6H9v6H4a1 1 0 0 1-1-1z"></path>
            </svg>
            <span>Home</span>
          </a>
          <a href="${base}pages/friends.html" class="li-nav-item ${activeNav === 'friends' ? 'active' : ''}" title="My Network">
            <span class="li-nav-icon-wrap">
              <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9">
                <path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2"></path>
                <circle cx="9" cy="7" r="4"></circle>
                <path d="M22 21v-2a4 4 0 0 0-3-3.87"></path>
                <path d="M16 3.13a4 4 0 0 1 0 7.75"></path>
              </svg>
              ${pendingRequestsCount > 0 ? `<span class="nav-badge">${pendingRequestsCount}</span>` : ''}
            </span>
            <span>Network</span>
          </a>
          <a href="${base}pages/groups.html" class="li-nav-item ${activeNav === 'groups' ? 'active' : ''}" title="Study Groups">
            <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9">
              <rect x="3" y="3" width="7" height="7" rx="1"></rect>
              <rect x="14" y="3" width="7" height="7" rx="1"></rect>
              <rect x="14" y="14" width="7" height="7" rx="1"></rect>
              <rect x="3" y="14" width="7" height="7" rx="1"></rect>
            </svg>
            <span>Groups</span>
          </a>
          <a href="${base}pages/marketplace.html" class="li-nav-item ${activeNav === 'marketplace' ? 'active' : ''}" title="Marketplace">
            <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9">
              <path d="M6 2 3 6v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2V6l-3-4Z"></path>
              <path d="M3 6h18"></path>
              <path d="M16 10a4 4 0 0 1-8 0"></path>
            </svg>
            <span>Market</span>
          </a>
          <a href="${base}pages/chat.html" class="li-nav-item ${activeNav === 'chat' ? 'active' : ''}" title="Messaging">
            <span class="li-nav-icon-wrap">
              <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9">
                <path d="M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z"></path>
              </svg>
              ${totalUnreadMessages > 0 ? `<span class="nav-badge" id="chatBadge">${totalUnreadMessages}</span>` : ''}
            </span>
            <span>Messaging</span>
          </a>
        </nav>

        <!-- Right: Mobile Search Toggle, Notifications Popover, Theme Toggle, Me Menu -->
        <div class="navbar-right">
          <button type="button" class="btn btn-ghost btn-icon show-mobile" id="mobileSearchToggleBtn" aria-label="Search">
            <svg width="19" height="19" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
              <circle cx="11" cy="11" r="8"></circle>
              <path d="m21 21-4.3-4.3"></path>
            </svg>
          </button>

          <!-- Notifications Bell Popover -->
          <div class="dropdown" id="notifDropdownWrap">
            <button type="button" class="li-nav-item li-nav-btn" id="notifBellBtn" aria-label="Notifications" title="Notifications">
              <span class="li-nav-icon-wrap">
                <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9">
                  <path d="M6 8a6 6 0 0 1 12 0c0 7 3 9 3 9H3s3-2 3-9"></path>
                  <path d="M10.3 21a1.94 1.94 0 0 0 3.4 0"></path>
                </svg>
                ${totalAlerts > 0 ? `<span class="nav-badge" id="notifBadge">${totalAlerts}</span>` : ''}
              </span>
              <span class="hide-mobile">Alerts</span>
            </button>
            <div class="notif-popover hidden" id="notifPopover" role="menu">
              <div class="notif-popover-head">
                <strong class="font-sm">Notifications</strong>
                <button type="button" class="btn btn-ghost btn-xs text-primary" id="notifMarkAllBtn">Mark all read</button>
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
                ? `<svg width="19" height="19" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                    <circle cx="12" cy="12" r="4"></circle>
                    <path d="M12 2v2M12 20v2M4.93 4.93l1.41 1.41M17.66 17.66l1.41 1.41M2 12h2M20 12h2M6.34 17.66l-1.41 1.41M19.07 4.93l-1.41 1.41"></path>
                  </svg>`
                : `<svg width="19" height="19" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                    <path d="M12 3a6 6 0 0 0 9 9 9 9 0 1 1-9-9Z"></path>
                  </svg>`}
            </span>
          </button>

          <!-- Me Profile Dropdown -->
          <div class="dropdown" id="userProfileDropdown">
            <button type="button" class="li-me-btn" id="userMenuBtn" aria-expanded="false" aria-haspopup="true" aria-label="User Profile Menu">
              <span class="avatar avatar-xs">
                <img src="${safeAvatar}" alt="${safeName}" />
                <span class="avatar-status online"></span>
              </span>
              <span class="li-me-label hide-mobile">Me &#9662;</span>
            </button>
            <div class="dropdown-menu li-me-menu" id="userMenuDropdown" role="menu">
              <div class="user-dropdown-header">
                <div class="flex items-center gap-2">
                  <span class="avatar avatar-md"><img src="${safeAvatar}" alt="${safeName}" /></span>
                  <div class="flex-col" style="min-width:0;">
                    <strong class="font-sm">${safeName}</strong>
                    <span class="font-xs text-secondary">${safeHeadline}</span>
                    <span class="badge badge-course badge-xs mt-1" style="width:fit-content;">${safeStudentId}</span>
                  </div>
                </div>
                <a href="${base}pages/profile.html" class="btn btn-outline-primary btn-xs btn-block mt-2">View Profile</a>
              </div>
              <div class="dropdown-divider"></div>
              <button type="button" class="dropdown-item" id="menuSecurityBtn" role="menuitem">
                <svg width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                  <path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"></path>
                </svg>
                <span>Security Center (2FA &amp; Sessions)</span>
              </button>
              <button type="button" class="dropdown-item" id="menuOpportunitiesBtn" role="menuitem">
                <svg width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                  <rect width="20" height="14" x="2" y="7" rx="2"></rect>
                  <path d="M16 21V5a2 2 0 0 0-2-2h-4a2 2 0 0 0-2 2v16"></path>
                </svg>
                <span>Opportunities Board</span>
              </button>
              <a href="${base}index.html?filter=saved" class="dropdown-item" role="menuitem">
                <svg width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                  <path d="m19 21-7-4-7 4V5a2 2 0 0 1 2-2h10a2 2 0 0 1 2 2v16z"></path>
                </svg>
                <span>Saved Posts</span>
              </a>
              <a href="${base}pages/ads-manager.html" class="dropdown-item" role="menuitem">
                <svg width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                  <path d="m3 11 18-5v12L3 14v-3z"></path>
                </svg>
                <span>Ads Manager</span>
              </a>
              <a href="${base}pages/checkout.html" class="dropdown-item" role="menuitem">
                <svg width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                  <circle cx="8" cy="21" r="1"></circle>
                  <circle cx="19" cy="21" r="1"></circle>
                  <path d="M2.05 2.05h2l2.66 12.42a2 2 0 0 0 2 1.58h9.78a2 2 0 0 0 1.95-1.57l1.65-7.43H5.12"></path>
                </svg>
                <span>Orders &amp; Checkout</span>
              </a>
              <div class="dropdown-divider"></div>
              <div class="flex items-center justify-between" style="padding: 4px 10px;">
                <span class="font-xs text-muted">Backend Status</span>
                <a
                  href="${base}api/docs"
                  target="_blank"
                  rel="noopener"
                  id="backendStatusBadge"
                  class="badge ${state.backendConnected ? 'badge-success' : 'badge-secondary'} badge-xs"
                  title="${state.backendConnected ? 'Connected to ASP.NET Core (.NET 10) REST API' : 'Offline LocalStorage Mode'}"
                >${state.backendConnected ? '.NET API Live' : 'Local Mode'}</a>
              </div>
              <a href="${base}pages/auth.html" class="dropdown-item" role="menuitem">
                <svg width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                  <path d="M15 3h4a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2h-4"></path>
                  <polyline points="10 17 15 12 10 7"></polyline>
                  <line x1="15" y1="12" x2="3" y2="12"></line>
                </svg>
                <span>Switch Account</span>
              </a>
              <button type="button" class="dropdown-item text-danger" id="logoutBtn" role="menuitem">
                <svg width="17" height="17" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
                  <path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4"></path>
                  <polyline points="16 17 21 12 16 7"></polyline>
                  <line x1="21" y1="12" x2="9" y2="12"></line>
                </svg>
                <span>Sign Out</span>
              </button>
            </div>
          </div>
        </div>
      </div>
    </header>
  `;

  attachNavbarStyles();
  attachNavbarListeners(mountElement, base);
  ensureNavbarGlobalListeners();
  ensureNavbarStateSubscriptions();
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
      <div class="search-dropdown-empty">No results for "${escapeHtml(q)}"</div>
      <a href="${base}pages/friends.html?q=${encodeURIComponent(q)}" class="search-dropdown-footer">Search directory &rarr;</a>
    `;
    return;
  }

  let html = '';
  if (users.length > 0) {
    html += `<div class="search-cat-label">People</div>`;
    html += users.slice(0, 4).map((u) => `
      <a href="${base}pages/profile.html?userId=${encodeURIComponent(u.id)}" class="search-dropdown-item" role="option">
        <span class="avatar avatar-xs"><img src="${escapeHtml(resolveAsset(u.avatar, base))}" alt="${escapeHtml(u.name)}" /></span>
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
        <span class="badge badge-course badge-xs">${escapeHtml(p.courseCode || 'POST')}</span>
        <div class="search-dropdown-meta">
          <span class="search-dropdown-name">${escapeHtml(p.title || 'Coursework Post')}</span>
        </div>
      </a>
    `).join('');
  }
  if (groups.length > 0) {
    html += `<div class="search-cat-label">Groups</div>`;
    html += groups.slice(0, 2).map((g) => `
      <a href="${base}pages/groups.html" class="search-dropdown-item" role="option">
        <span class="badge badge-secondary badge-xs">${escapeHtml(g.code || 'GRP')}</span>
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
        <span class="badge badge-primary badge-xs">${escapeHtml(o.type || 'Role')}</span>
        <div class="search-dropdown-meta">
          <span class="search-dropdown-name">${escapeHtml(o.title)}</span>
          <span class="search-dropdown-sub">${escapeHtml(o.organization)}</span>
        </div>
      </a>
    `).join('');
  }
  if (marketplace.length > 0) {
    html += `<div class="search-cat-label">Marketplace</div>`;
    html += marketplace.slice(0, 2).map((m) => `
      <a href="${base}pages/marketplace.html" class="search-dropdown-item" role="option">
        <span class="badge badge-accent badge-xs">$${escapeHtml(m.price)}</span>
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
  mountElement.querySelector('#navDrawerBtn')?.addEventListener('click', () => {
    document.body.classList.toggle('drawer-open');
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
        ? `<svg width="19" height="19" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
            <circle cx="12" cy="12" r="4"></circle>
            <path d="M12 2v2M12 20v2M4.93 4.93l1.41 1.41M17.66 17.66l1.41 1.41M2 12h2M20 12h2M6.34 17.66l-1.41 1.41M19.07 4.93l-1.41 1.41"></path>
          </svg>`
        : `<svg width="19" height="19" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
            <path d="M12 3a6 6 0 0 0 9 9 9 9 0 1 1-9-9Z"></path>
          </svg>`;
    }
  });

  // Notifications popover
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

  // Global search form submit & live unified dropdown
  const searchForm = mountElement.querySelector('#navbarSearchForm');
  const searchInput = mountElement.querySelector('#globalSearchInput');
  const searchDropdown = mountElement.querySelector('#navbarSearchDropdown');
  if (searchForm && searchInput) {
    searchForm.addEventListener('submit', (e) => {
      e.preventDefault();
      const query = searchInput.value.trim();
      if (query) {
        window.location.href = `${base}pages/friends.html?q=${encodeURIComponent(query)}`;
      }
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
          // Offline local fallback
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

  // User Dropdown toggle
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
    .li-navbar {
      position: sticky; top: 0; left: 0; right: 0;
      height: var(--navbar-height);
      background-color: var(--bg-surface);
      border-bottom: 1px solid var(--border-color);
      z-index: var(--z-index-sticky);
    }
    .navbar-container {
      display: flex; align-items: center; justify-content: space-between;
      height: 100%; max-width: var(--max-content-width);
      margin: 0 auto; padding: 0 var(--space-3); gap: var(--space-3);
    }
    .navbar-left { display: flex; align-items: center; gap: var(--space-2); flex: 1; min-width: 0; max-width: 440px; }
    .navbar-toggle-btn { display: flex; align-items: center; justify-content: center; width: 40px; height: 40px; color: var(--text-primary); border-radius: var(--radius-full); background: none; border: none; cursor: pointer; flex-shrink: 0; }
    .navbar-toggle-btn:hover { background-color: var(--bg-surface-hover); }
    .navbar-brand { display: flex; align-items: center; gap: 8px; text-decoration: none; color: var(--text-primary); flex-shrink: 0; }
    .li-logo-mark {
      display: inline-flex; align-items: center; justify-content: center;
      width: 34px; height: 34px; border-radius: 6px;
      background-color: var(--color-primary); color: #ffffff;
      font-weight: 800; font-size: 0.95rem; letter-spacing: -0.04em;
    }
    .brand-title { font-weight: 700; font-size: 0.98rem; letter-spacing: -0.02em; color: var(--text-primary); }
    .navbar-search { position: relative; flex: 1; min-width: 0; max-width: 280px; }
    .navbar-search-input {
      height: 36px; border-radius: var(--radius-full);
      background-color: var(--bg-surface-subtle); border: 1px solid var(--border-color);
      padding-left: 2.25rem; font-size: var(--font-sm);
    }
    .navbar-search-input:focus { background-color: var(--bg-surface); border-color: var(--color-primary); }
    .navbar-search-dropdown {
      position: absolute; top: calc(100% + 6px); left: 0; right: 0; min-width: 280px;
      background: var(--bg-surface); border: 1px solid var(--border-color);
      border-radius: var(--radius-md); box-shadow: var(--shadow-lg);
      z-index: var(--z-index-dropdown); overflow: hidden; max-height: 400px; overflow-y: auto;
    }
    .search-cat-label { padding: 6px 12px 2px; font-size: 0.68rem; font-weight: 700; text-transform: uppercase; letter-spacing: 0.05em; color: var(--text-muted); }
    .search-dropdown-item { display: flex; align-items: center; gap: 10px; padding: 8px 12px; text-decoration: none; color: var(--text-primary); border-bottom: 1px solid var(--border-color-light); }
    .search-dropdown-item:hover { background: var(--bg-surface-hover); }
    .search-dropdown-meta { display: flex; flex-direction: column; min-width: 0; }
    .search-dropdown-name { font-size: var(--font-sm); font-weight: 600; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .search-dropdown-sub { font-size: var(--font-xs); color: var(--text-muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .search-dropdown-empty { padding: 12px; font-size: var(--font-xs); color: var(--text-muted); text-align: center; }
    .search-dropdown-footer { display: block; padding: 8px 12px; text-align: center; font-size: var(--font-xs); font-weight: 600; color: var(--color-primary); text-decoration: none; background: var(--bg-surface-subtle); }
    .li-nav-strip { display: flex; align-items: stretch; height: 100%; gap: 2px; }
    .li-nav-item {
      position: relative; display: flex; flex-direction: column; align-items: center; justify-content: center;
      min-width: 68px; height: 100%; padding: 0 8px; gap: 2px;
      color: var(--text-secondary); font-size: 0.6875rem; font-weight: 500;
      text-decoration: none; background: none; border: none; cursor: pointer;
      border-bottom: 2px solid transparent; transition: color var(--transition-fast);
    }
    .li-nav-item:hover { color: var(--text-primary); }
    .li-nav-item.active { color: var(--text-primary); border-bottom-color: var(--text-primary); font-weight: 600; }
    .li-nav-btn { height: var(--navbar-height); min-width: 62px; }
    .li-nav-icon-wrap { position: relative; display: inline-flex; }
    .nav-badge {
      position: absolute; top: -5px; right: -8px; min-width: 16px; height: 16px;
      padding: 0 4px; border-radius: var(--radius-full);
      background: var(--color-danger); color: #fff; font-size: 0.65rem; font-weight: 700;
      display: inline-flex; align-items: center; justify-content: center; border: 2px solid var(--bg-surface);
    }
    .navbar-right { display: flex; align-items: center; gap: 4px; flex-shrink: 0; }
    .li-me-btn { display: inline-flex; flex-direction: column; align-items: center; justify-content: center; gap: 1px; padding: 4px 8px; background: none; border: none; cursor: pointer; color: var(--text-secondary); }
    .li-me-btn:hover { color: var(--text-primary); }
    .li-me-label { font-size: 0.6875rem; font-weight: 500; }
    .li-me-menu { min-width: 264px; padding: var(--space-2); }
    .user-dropdown-header { padding: 8px; }
    .notif-popover {
      position: absolute; top: calc(100% + 4px); right: 0; width: 320px; max-width: calc(100vw - 24px);
      background: var(--bg-surface); border: 1px solid var(--border-color);
      border-radius: var(--radius-md); box-shadow: var(--shadow-lg); z-index: var(--z-index-dropdown); overflow: hidden;
    }
    .notif-popover-head { display: flex; align-items: center; justify-content: space-between; padding: 10px 14px; border-bottom: 1px solid var(--border-color); }
    .notif-popover-list { max-height: 340px; overflow-y: auto; }
    .notif-item { display: flex; align-items: flex-start; gap: 10px; padding: 10px 14px; text-decoration: none; color: var(--text-primary); border-bottom: 1px solid var(--border-color-light); }
    .notif-item:hover { background: var(--bg-surface-hover); }
    .notif-item.unread { background: var(--color-primary-light); }
    .notif-dot { width: 8px; height: 8px; border-radius: 50%; margin-top: 5px; background: transparent; flex-shrink: 0; }
    .notif-item.unread .notif-dot { background: var(--color-primary); }
    .notif-empty { padding: 20px; text-align: center; }
    @media (max-width: 768px) {
      .navbar-search { display: none; }
      .navbar-search.mobile-search-open {
        display: block; position: fixed; top: var(--navbar-height); left: 0; right: 0;
        max-width: none; padding: 8px 12px; background: var(--bg-surface);
        border-bottom: 1px solid var(--border-color); box-shadow: var(--shadow-md); z-index: var(--z-index-dropdown);
      }
      .navbar-search.mobile-search-open .navbar-search-dropdown { position: static; margin-top: 8px; min-width: 0; }
      .li-nav-btn { min-width: 40px; padding: 0 4px; }
      .li-me-btn { padding: 2px 4px; }
      .navbar-container { padding: 0 8px; gap: 6px; }
      .navbar-right { gap: 2px; }
      .btn-icon { width: 36px; height: 36px; }
    }
    @media (max-width: 360px) {
      .brand-title { display: none; }
    }
  `;
  document.head.appendChild(style);
}
