/**
 * CampusConnect — LinkedIn-Style Left-Rail Profile Identity Card & Sidebar (v3.0.0)
 * js/components/sidebar.js
 */

import { state } from '../store/state.js';
import { getBasePath } from './navbar.js';
import { openSecurityCenterModal } from './securityModal.js';
import { openOpportunitiesModal } from './opportunitiesModal.js';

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

export function renderSidebar(mountElement, options = {}) {
  if (!mountElement) return;
  const base = options.basePath !== undefined ? options.basePath : getBasePath();
  const activePage = options.activePage || 'feed';
  const currentUser = state.getCurrentUser();
  const safeName = escapeHtml(currentUser ? currentUser.name : 'Student Scholar');
  const safeHeadline = escapeHtml(currentUser ? (currentUser.headline || currentUser.major) : 'Computer Science');
  const safeUniversity = escapeHtml(currentUser ? (currentUser.university || 'Pacific University') : 'Pacific University');
  const safeAvatar = escapeHtml(resolveAsset(currentUser ? currentUser.avatar : '', base));
  const connectionsCount = currentUser && Array.isArray(currentUser.friends) ? currentUser.friends.length : 0;
  const savedCount = typeof state.getSavedPostIds === 'function' ? state.getSavedPostIds().length : 0;

  mountElement.innerHTML = `
    <nav class="sidebar-nav" aria-label="Main Navigation">
      <!-- Mobile Drawer Header -->
      <div class="sidebar-drawer-header show-mobile">
        <div class="flex items-center gap-2">
          <span class="avatar avatar-sm"><img src="${safeAvatar}" alt="${safeName}" /></span>
          <div class="flex flex-col">
            <strong class="font-sm">${safeName}</strong>
            <span class="font-xs text-muted">${safeHeadline}</span>
          </div>
        </div>
        <button class="btn btn-ghost btn-icon-sm" id="sidebarCloseBtn" aria-label="Close Navigation Drawer">
          <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
            <path d="M18 6 6 18"></path><path d="m6 6 12 12"></path>
          </svg>
        </button>
      </div>

      <!-- Classic LinkedIn Identity Card -->
      <div class="card li-id-card hide-mobile">
        <div class="li-id-cover"></div>
        <div class="li-id-avatar-wrap">
          <a href="${base}pages/profile.html">
            <img src="${safeAvatar}" alt="${safeName}" class="li-id-avatar" />
          </a>
        </div>
        <div class="li-id-body">
          <a href="${base}pages/profile.html" class="li-id-name">${safeName}</a>
          <p class="li-id-headline">${safeHeadline}</p>
          <span class="li-id-uni">${safeUniversity}</span>
        </div>
        <div class="li-id-stats">
          <a href="${base}pages/friends.html" class="li-id-stat">
            <span>Connections</span>
            <strong>${connectionsCount}</strong>
          </a>
          <a href="${base}index.html?filter=saved" class="li-id-stat">
            <span>Saved Posts</span>
            <strong>${savedCount}</strong>
          </a>
        </div>
        <div class="li-id-quick">
          <button type="button" class="li-id-quick-btn" id="sidebarOppBtn">
            <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><rect width="20" height="14" x="2" y="7" rx="2"></rect><path d="M16 21V5a2 2 0 0 0-2-2h-4a2 2 0 0 0-2 2v16"></path></svg>
            <span>Opportunities Board</span>
          </button>
          <button type="button" class="li-id-quick-btn" id="sidebarSecBtn">
            <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"></path></svg>
            <span>Security Center</span>
          </button>
        </div>
      </div>

      <!-- Navigation Menu Card -->
      <div class="card li-nav-card">
        <div class="sidebar-section-title">Workspace</div>
        <ul class="sidebar-menu">
          <li><a href="${base}index.html" class="sidebar-link ${activePage === 'feed' ? 'active' : ''}" data-nav="feed"><span>Feed &amp; Updates</span></a></li>
          <li><a href="${base}pages/profile.html" class="sidebar-link ${activePage === 'profile' ? 'active' : ''}" data-nav="profile"><span>My Profile</span></a></li>
          <li><a href="${base}pages/friends.html" class="sidebar-link ${activePage === 'friends' ? 'active' : ''}" data-nav="friends"><span>My Network</span></a></li>
          <li><a href="${base}pages/chat.html" class="sidebar-link ${activePage === 'chat' ? 'active' : ''}" data-nav="chat"><span>Messaging</span></a></li>
          <li><a href="${base}pages/groups.html" class="sidebar-link ${activePage === 'groups' ? 'active' : ''}" data-nav="groups"><span>Study Groups</span></a></li>
          <li><a href="${base}pages/marketplace.html" class="sidebar-link ${activePage === 'marketplace' ? 'active' : ''}" data-nav="marketplace"><span>Marketplace</span></a></li>
          <li><a href="${base}pages/ads-manager.html" class="sidebar-link ${activePage === 'ads' ? 'active' : ''}" data-nav="ads"><span>Ads Manager</span></a></li>
          <li><a href="${base}pages/checkout.html" class="sidebar-link ${activePage === 'checkout' ? 'active' : ''}" data-nav="checkout"><span>Orders &amp; Checkout</span></a></li>
          <li><a href="${base}pages/auth.html" class="sidebar-link ${activePage === 'auth' ? 'active' : ''}" data-nav="auth"><span>Sign In / Switch</span></a></li>
        </ul>
      </div>

      <!-- Followed Topics / Hashtags -->
      <div class="card li-nav-card">
        <div class="sidebar-section-title">Followed Hashtags</div>
        <div class="coursework-tag-cloud">
          <a href="${base}index.html?filter=CS501" class="li-hash-link">#CS501</a>
          <a href="${base}index.html?filter=AI602" class="li-hash-link">#AI602</a>
          <a href="${base}index.html?filter=WT301" class="li-hash-link">#WT301</a>
          <a href="${base}index.html?filter=BIO420" class="li-hash-link">#BIO420</a>
          <a href="${base}index.html?filter=SEC550" class="li-hash-link">#SEC550</a>
          <a href="${base}index.html?filter=ROB401" class="li-hash-link">#ROB401</a>
        </div>
      </div>

      <div class="sidebar-footer">
        <p class="font-xs text-muted">CampusConnect &copy; 2026 &bull; v3.0.0</p>
      </div>
    </nav>
  `;

  ensureBackdrop();
  attachSidebarListeners(mountElement);
  attachSidebarStyles();
  setupSmartStickyRails();
}

export function renderMobileBottomNav(mountElement, options = {}) {
  if (!mountElement) return;
  const base = options.basePath !== undefined ? options.basePath : getBasePath();
  const activePage = options.activePage || 'feed';

  mountElement.innerHTML = `
    <nav class="mobile-bottom-nav" aria-label="Mobile Bottom Navigation">
      <a href="${base}index.html" class="mobile-bottom-nav-item ${activePage === 'feed' ? 'active' : ''}">
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="m3 9 9-7 9 7v11a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z"></path><polyline points="9 22 9 12 15 12 15 22"></polyline></svg>
        <span>Home</span>
      </a>
      <a href="${base}pages/friends.html" class="mobile-bottom-nav-item ${activePage === 'friends' ? 'active' : ''}">
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2"></path><circle cx="9" cy="7" r="4"></circle></svg>
        <span>Network</span>
      </a>
      <a href="${base}pages/chat.html" class="mobile-bottom-nav-item ${activePage === 'chat' ? 'active' : ''}">
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z"></path></svg>
        <span>Chat</span>
      </a>
      <a href="${base}pages/groups.html" class="mobile-bottom-nav-item ${activePage === 'groups' ? 'active' : ''}">
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><rect x="3" y="3" width="7" height="7" rx="1"></rect><rect x="14" y="3" width="7" height="7" rx="1"></rect><rect x="14" y="14" width="7" height="7" rx="1"></rect><rect x="3" y="14" width="7" height="7" rx="1"></rect></svg>
        <span>Groups</span>
      </a>
      <a href="${base}pages/profile.html" class="mobile-bottom-nav-item ${activePage === 'profile' ? 'active' : ''}">
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2"><path d="M19 21v-2a4 4 0 0 0-4-4H9a4 4 0 0 0-4 4v2"></path><circle cx="12" cy="7" r="4"></circle></svg>
        <span>Profile</span>
      </a>
    </nav>
  `;
}

function ensureBackdrop() {
  if (typeof document === 'undefined') return;
  let backdrop = document.querySelector('.drawer-backdrop');
  if (!backdrop) {
    backdrop = document.createElement('div');
    backdrop.className = 'drawer-backdrop';
    backdrop.addEventListener('click', () => document.body.classList.remove('drawer-open'));
    document.body.appendChild(backdrop);
  }
}

function attachSidebarListeners(mountElement) {
  mountElement.querySelector('#sidebarCloseBtn')?.addEventListener('click', () => {
    document.body.classList.remove('drawer-open');
  });
  mountElement.querySelector('#sidebarOppBtn')?.addEventListener('click', () => openOpportunitiesModal('browse'));
  mountElement.querySelector('#sidebarSecBtn')?.addEventListener('click', () => openSecurityCenterModal('mfa'));
  mountElement.querySelectorAll('.sidebar-link').forEach((link) => {
    link.addEventListener('click', () => document.body.classList.remove('drawer-open'));
  });
}

let stickyRailsInitialized = false;
let stickyRailResizeObserver = null;

function syncStickyRails() {
  if (typeof window === 'undefined' || typeof document === 'undefined') return;
  const rails = document.querySelectorAll('.sidebar-left, .sidebar-right');
  if (!rails.length) return;

  if (window.innerWidth <= 768) {
    rails.forEach((rail) => { rail.style.top = ''; });
    return;
  }

  const nav = document.querySelector('.navbar');
  const navH = nav ? nav.offsetHeight : 56;
  const topOffset = navH + 16;
  const bottomGap = 16;
  const vh = window.innerHeight;

  rails.forEach((rail) => {
    const h = rail.offsetHeight;
    if (h + topOffset + bottomGap <= vh) {
      rail.style.top = `${topOffset}px`;
    } else {
      rail.style.top = `${Math.min(topOffset, vh - h - bottomGap)}px`;
    }
  });
}

function setupSmartStickyRails() {
  if (typeof window === 'undefined' || typeof document === 'undefined') return;

  if (!stickyRailsInitialized) {
    stickyRailsInitialized = true;
    window.addEventListener('resize', syncStickyRails);
    if (typeof ResizeObserver === 'function') {
      stickyRailResizeObserver = new ResizeObserver(() => syncStickyRails());
    }
  }

  if (stickyRailResizeObserver) {
    stickyRailResizeObserver.disconnect();
    document.querySelectorAll('.sidebar-left, .sidebar-right').forEach((rail) => {
      stickyRailResizeObserver.observe(rail);
    });
  }

  syncStickyRails();
  if (typeof window.requestAnimationFrame === 'function') {
    window.requestAnimationFrame(syncStickyRails);
  }
}

function attachSidebarStyles() {
  if (typeof document === 'undefined' || document.getElementById('sidebar-inline-styles')) return;
  const style = document.createElement('style');
  style.id = 'sidebar-inline-styles';
  style.textContent = `
    .sidebar-nav { display: flex; flex-direction: column; gap: 10px; }
    .sidebar-drawer-header { display: flex; align-items: center; justify-content: space-between; padding-bottom: var(--space-3); border-bottom: 1px solid var(--border-color); }
    .li-id-card { text-align: center; }
    .li-id-cover { height: 52px; background: linear-gradient(125deg, #0a66c2 0%, #378fe9 55%, #004182 100%); }
    .li-id-avatar-wrap { margin-top: -32px; display: flex; justify-content: center; }
    .li-id-avatar { width: 64px; height: 64px; border-radius: 50%; object-fit: cover; border: 3px solid var(--bg-card); background: var(--bg-surface); }
    .li-id-body { padding: 10px 14px 12px; border-bottom: 1px solid var(--border-color-light); }
    .li-id-name { display: block; font-size: var(--font-base); font-weight: 600; color: var(--text-primary); text-decoration: none; }
    .li-id-name:hover { text-decoration: underline; color: var(--color-primary); }
    .li-id-headline { font-size: var(--font-xs); color: var(--text-secondary); margin: 4px 0; line-height: 1.35; }
    .li-id-uni { font-size: 0.7rem; color: var(--text-muted); }
    .li-id-stats { padding: 8px 0; border-bottom: 1px solid var(--border-color-light); }
    .li-id-stat { display: flex; align-items: center; justify-content: space-between; padding: 5px 14px; font-size: var(--font-xs); color: var(--text-secondary); text-decoration: none; }
    .li-id-stat:hover { background: var(--bg-surface-hover); }
    .li-id-stat strong { color: var(--color-primary); font-weight: 600; }
    .li-id-quick { display: flex; flex-direction: column; padding: 4px 0; }
    .li-id-quick-btn { display: flex; align-items: center; gap: 8px; padding: 8px 14px; font-size: var(--font-xs); font-weight: 600; color: var(--text-primary); background: none; border: none; cursor: pointer; text-align: left; }
    .li-id-quick-btn:hover { background: var(--bg-surface-hover); color: var(--color-primary); }
    .li-nav-card { padding: 8px; }
    .sidebar-section-title { font-size: 0.7rem; font-weight: 700; color: var(--text-muted); text-transform: uppercase; letter-spacing: 0.04em; padding: 2px 10px 6px; }
    .sidebar-menu { display: flex; flex-direction: column; gap: 1px; list-style: none; margin: 0; padding: 0; }
    .sidebar-link { display: flex; align-items: center; gap: 8px; padding: 6px 10px; font-size: var(--font-xs); font-weight: 500; color: var(--text-secondary); border-radius: var(--radius-sm); text-decoration: none; transition: background var(--transition-fast), color var(--transition-fast); }
    .sidebar-link:hover { background: var(--bg-surface-hover); color: var(--text-primary); }
    .sidebar-link.active { background: var(--color-primary-light); color: var(--color-primary); font-weight: 600; }
    .coursework-tag-cloud { display: flex; flex-wrap: wrap; gap: 6px; padding: 2px 8px 4px; }
    .li-hash-link { font-size: 0.72rem; font-weight: 600; color: var(--text-secondary); text-decoration: none; padding: 3px 8px; border-radius: var(--radius-full); background: var(--bg-surface-subtle); }
    .li-hash-link:hover { color: var(--color-primary); background: var(--color-primary-light); }
    .sidebar-footer { padding: 4px 10px; }
  `;
  document.head.appendChild(style);
}
