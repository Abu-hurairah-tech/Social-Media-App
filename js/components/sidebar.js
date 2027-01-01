/**
 * CampusConnect — Minimal Left Navigation Rail & Mobile Drawer (v4.0.0)
 * js/components/sidebar.js
 */

import { state } from '../store/state.js';
import { getBasePath } from './navbar.js';
import { openSecurityCenterModal } from './securityModal.js';
import { openOpportunitiesModal } from './opportunitiesModal.js';
import { resolveUserAvatar } from '../utils/avatar.js';
import { initDesktopRailDrawers } from './railDrawers.js';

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
  const safeStudentId = escapeHtml(currentUser ? (currentUser.studentId || 'PU-SCHOLAR') : 'PU-SCHOLAR');
  const safeAvatar = escapeHtml(resolveUserAvatar(currentUser ? currentUser.avatar : '', currentUser ? currentUser.name : 'Student Scholar', base));
  const connectionsCount = currentUser && Array.isArray(currentUser.friends) ? currentUser.friends.length : 0;
  const savedCount = typeof state.getSavedPostIds === 'function' ? state.getSavedPostIds().length : 0;

  const { incoming } = state.getFriendRequests();
  const pendingReq = incoming ? incoming.length : 0;
  const unreadChat = state.getConversations().reduce((acc, c) => acc + (c.unreadCount || 0), 0);

  mountElement.innerHTML = `
    <nav class="sidebar-nav ed-rail" aria-label="Main Navigation">
      <!-- Mobile Drawer Close Header -->
      <div class="sidebar-drawer-header show-mobile">
        <div class="flex items-center gap-2">
          <span class="avatar avatar-sm"><img src="${safeAvatar}" alt="${safeName}" /></span>
          <div class="flex flex-col">
            <strong class="font-sm">${safeName}</strong>
            <span class="font-mono text-muted" style="font-size:0.64rem;">${safeStudentId}</span>
          </div>
        </div>
        <button class="btn btn-ghost btn-icon-sm" id="sidebarCloseBtn" aria-label="Close Navigation Drawer">
          <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8">
            <path d="M18 6 6 18"></path><path d="m6 6 12 12"></path>
          </svg>
        </button>
      </div>

      <!-- Compact Scholar Identity -->
      <a href="${base}pages/profile.html" class="ed-rail-user hide-mobile">
        <span class="avatar avatar-sm"><img src="${safeAvatar}" alt="${safeName}" /></span>
        <div class="ed-rail-user-meta">
          <span class="ed-rail-user-name">${safeName}</span>
          <span class="ed-rail-user-code">${safeStudentId}</span>
        </div>
      </a>

      <div class="ed-rail-stats hide-mobile">
        <a href="${base}pages/friends.html" class="ed-rail-stat"><strong>${connectionsCount}</strong><span>Peers</span></a>
        <span class="ed-rail-stat-sep">/</span>
        <a href="${base}index.html?filter=saved" class="ed-rail-stat"><strong>${savedCount}</strong><span>Saved</span></a>
      </div>

      <!-- Minimal Vertical Nav Links -->
      <div class="ed-rail-section">
        <ul class="sidebar-menu">
          <li>
            <a href="${base}index.html" class="sidebar-link ${activePage === 'feed' ? 'active' : ''}" data-nav="feed">
              <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7"><path d="m3 10 9-7 9 7v10a1 1 0 0 1-1 1h-5v-6H9v6H4a1 1 0 0 1-1-1z"></path></svg>
              <span>Showcase</span>
            </a>
          </li>
          <li>
            <a href="${base}pages/profile.html" class="sidebar-link ${activePage === 'profile' ? 'active' : ''}" data-nav="profile">
              <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7"><circle cx="12" cy="8" r="4"></circle><path d="M5 20a7 7 0 0 1 14 0"></path></svg>
              <span>Profile</span>
            </a>
          </li>
          <li>
            <a href="${base}pages/friends.html" class="sidebar-link ${activePage === 'friends' ? 'active' : ''}" data-nav="friends">
              <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7"><circle cx="9" cy="7" r="4"></circle><path d="M2 21v-2a4 4 0 0 1 4-4h6a4 4 0 0 1 4 4v2"></path><path d="M16 3.13a4 4 0 0 1 0 7.75"></path></svg>
              <span>Directory</span>
              ${pendingReq > 0 ? `<span class="ed-rail-count">${pendingReq}</span>` : ''}
            </a>
          </li>
          <li>
            <a href="${base}pages/chat.html" class="sidebar-link ${activePage === 'chat' ? 'active' : ''}" data-nav="chat">
              <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7"><path d="M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z"></path></svg>
              <span>Messages</span>
              ${unreadChat > 0 ? `<span class="ed-rail-count">${unreadChat}</span>` : ''}
            </a>
          </li>
          <li>
            <a href="${base}pages/groups.html" class="sidebar-link ${activePage === 'groups' ? 'active' : ''}" data-nav="groups">
              <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7"><rect x="3" y="3" width="7" height="7" rx="1"></rect><rect x="14" y="3" width="7" height="7" rx="1"></rect><rect x="14" y="14" width="7" height="7" rx="1"></rect><rect x="3" y="14" width="7" height="7" rx="1"></rect></svg>
              <span>Cohorts</span>
            </a>
          </li>
          <li>
            <a href="${base}pages/marketplace.html" class="sidebar-link ${activePage === 'marketplace' ? 'active' : ''}" data-nav="marketplace">
              <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7"><path d="M6 2 3 6v14a2 2 0 0 0 2 2h14a2 2 0 0 0 2-2V6l-3-4Z"></path><path d="M3 6h18"></path></svg>
              <span>Exchange</span>
            </a>
          </li>
          <li>
            <a href="${base}pages/ads-manager.html" class="sidebar-link ${activePage === 'ads' ? 'active' : ''}" data-nav="ads">
              <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7"><path d="m3 11 18-5v12L3 14v-3z"></path></svg>
              <span>Campaigns</span>
            </a>
          </li>
          <li>
            <a href="${base}pages/checkout.html" class="sidebar-link ${activePage === 'checkout' ? 'active' : ''}" data-nav="checkout">
              <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7"><rect x="2" y="5" width="20" height="14" rx="2"></rect><line x1="2" y1="10" x2="22" y2="10"></line></svg>
              <span>Billing</span>
            </a>
          </li>
        </ul>
      </div>

      <div class="ed-rail-divider"></div>

      <!-- Quick Workspace Tools -->
      <div class="ed-rail-section">
        <div class="ed-rail-label">Workspace</div>
        <button type="button" class="sidebar-link ed-rail-btn" id="sidebarOppBtn">
          <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7"><rect width="20" height="14" x="2" y="7" rx="2"></rect><path d="M16 21V5a2 2 0 0 0-2-2h-4a2 2 0 0 0-2 2v16"></path></svg>
          <span>Opportunities</span>
        </button>
        <button type="button" class="sidebar-link ed-rail-btn" id="sidebarSecBtn">
          <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7"><path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"></path></svg>
          <span>Security &amp; 2FA</span>
        </button>
        <a href="${base}pages/auth.html" class="sidebar-link ${activePage === 'auth' ? 'active' : ''}">
          <svg width="15" height="15" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.7"><path d="M15 3h4a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2h-4"></path><polyline points="10 17 15 12 10 7"></polyline><line x1="15" y1="12" x2="3" y2="12"></line></svg>
          <span>Switch Account</span>
        </a>
      </div>

      <div class="ed-rail-divider"></div>

      <!-- Course Channels -->
      <div class="ed-rail-section">
        <div class="ed-rail-label">Channels</div>
        <div class="ed-rail-tags">
          <a href="${base}index.html?filter=CS501" class="ed-hash-chip">CS-501</a>
          <a href="${base}index.html?filter=AI602" class="ed-hash-chip">AI-602</a>
          <a href="${base}index.html?filter=WT301" class="ed-hash-chip">WT-301</a>
          <a href="${base}index.html?filter=BIO420" class="ed-hash-chip">BIO-420</a>
          <a href="${base}index.html?filter=SEC550" class="ed-hash-chip">SEC-550</a>
          <a href="${base}index.html?filter=ROB401" class="ed-hash-chip">ROB-401</a>
        </div>
      </div>

      <div class="ed-rail-footer">Punjab University</div>
    </nav>
  `;

  ensureBackdrop();
  attachSidebarListeners(mountElement);
  attachSidebarStyles();
  setupSmartStickyRails();
  initDesktopRailDrawers();
}

export function renderMobileBottomNav(mountElement, options = {}) {
  if (!mountElement) return;
  const base = options.basePath !== undefined ? options.basePath : getBasePath();
  const activePage = options.activePage || 'feed';

  mountElement.innerHTML = `
    <nav class="mobile-bottom-nav" aria-label="Mobile Bottom Navigation">
      <a href="${base}index.html" class="mobile-bottom-nav-item ${activePage === 'feed' ? 'active' : ''}">
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"><path d="m3 10 9-7 9 7v10a1 1 0 0 1-1 1h-5v-6H9v6H4a1 1 0 0 1-1-1z"></path></svg>
        <span>Feed</span>
      </a>
      <a href="${base}pages/friends.html" class="mobile-bottom-nav-item ${activePage === 'friends' ? 'active' : ''}">
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"><circle cx="9" cy="7" r="4"></circle><path d="M2 21v-2a4 4 0 0 1 4-4h6a4 4 0 0 1 4 4v2"></path></svg>
        <span>Peers</span>
      </a>
      <a href="${base}pages/chat.html" class="mobile-bottom-nav-item ${activePage === 'chat' ? 'active' : ''}">
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"><path d="M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z"></path></svg>
        <span>Chat</span>
      </a>
      <a href="${base}pages/groups.html" class="mobile-bottom-nav-item ${activePage === 'groups' ? 'active' : ''}">
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"><rect x="3" y="3" width="7" height="7" rx="1"></rect><rect x="14" y="3" width="7" height="7" rx="1"></rect><rect x="14" y="14" width="7" height="7" rx="1"></rect><rect x="3" y="14" width="7" height="7" rx="1"></rect></svg>
        <span>Cohorts</span>
      </a>
      <a href="${base}pages/profile.html" class="mobile-bottom-nav-item ${activePage === 'profile' ? 'active' : ''}">
        <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8"><circle cx="12" cy="8" r="4"></circle><path d="M5 20a7 7 0 0 1 14 0"></path></svg>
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

  if (window.innerWidth <= 768 || window.innerWidth >= 1025) {
    rails.forEach((rail) => { rail.style.top = ''; });
    return;
  }

  const nav = document.querySelector('.navbar');
  const navH = nav ? nav.offsetHeight : 54;
  const topOffset = navH + 20;
  const bottomGap = 20;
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
    .ed-rail { display: flex; flex-direction: column; gap: 12px; padding-right: 4px; }
    .sidebar-drawer-header { display: flex; align-items: center; justify-content: space-between; padding-bottom: 12px; border-bottom: 1px solid var(--border-color); }
    .ed-rail-user {
      display: flex; align-items: center; gap: 10px; padding: 6px 8px; border-radius: var(--radius-md);
      text-decoration: none; color: var(--text-primary);
      transition: background-color var(--transition-fast);
    }
    .ed-rail-user:hover { background-color: var(--bg-surface); }
    .ed-rail-user-meta { display: flex; flex-direction: column; min-width: 0; }
    .ed-rail-user-name { font-size: 0.85rem; font-weight: 600; color: var(--text-primary); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .ed-rail-user-code { font-family: var(--font-mono); font-size: 0.64rem; color: var(--text-muted); }
    .ed-rail-stats { display: flex; align-items: center; gap: 10px; padding: 0 10px 4px; font-family: var(--font-mono); font-size: 0.68rem; color: var(--text-muted); }
    .ed-rail-stat { display: inline-flex; align-items: baseline; gap: 5px; color: var(--text-secondary); text-decoration: none; }
    .ed-rail-stat strong { color: var(--text-primary); font-weight: 600; }
    .ed-rail-stat:hover strong { color: var(--color-primary); }
    .ed-rail-stat-sep { color: var(--border-color-strong); }
    .ed-rail-divider { height: 1px; background-color: var(--border-color); margin: 2px 8px; }
    .ed-rail-section { display: flex; flex-direction: column; gap: 2px; }
    .ed-rail-label { font-family: var(--font-mono); font-size: 0.62rem; text-transform: uppercase; letter-spacing: 0.08em; color: var(--text-muted); padding: 2px 10px 4px; }
    .sidebar-menu { display: flex; flex-direction: column; gap: 1px; list-style: none; margin: 0; padding: 0; }
    .sidebar-link {
      position: relative; display: flex; align-items: center; gap: 10px;
      padding: 7px 10px; font-size: 0.82rem; font-weight: 500;
      color: var(--text-secondary); border-radius: var(--radius-md);
      text-decoration: none; width: 100%; background: none; border: none; cursor: pointer;
      transition: background-color var(--transition-fast), color var(--transition-fast);
    }
    .sidebar-link svg { color: var(--text-muted); flex-shrink: 0; transition: color var(--transition-fast); }
    .sidebar-link:hover { background-color: var(--bg-surface); color: var(--text-primary); }
    .sidebar-link:hover svg { color: var(--text-primary); }
    .sidebar-link.active { background-color: var(--bg-surface); color: var(--text-primary); font-weight: 600; }
    .sidebar-link.active::before {
      content: ''; position: absolute; left: 0; top: 7px; bottom: 7px;
      width: 2px; border-radius: 2px; background-color: var(--color-primary);
    }
    .sidebar-link.active svg { color: var(--color-primary); }
    .ed-rail-count {
      margin-left: auto; font-family: var(--font-mono); font-size: 0.62rem;
      padding: 1px 6px; border-radius: 4px;
      background-color: rgba(255, 77, 45, 0.14); color: var(--color-primary);
    }
    .ed-rail-tags { display: flex; flex-wrap: wrap; gap: 5px; padding: 2px 8px; }
    .ed-hash-chip {
      font-family: var(--font-mono); font-size: 0.66rem; color: var(--text-secondary);
      padding: 3px 7px; border-radius: 5px; border: 1px solid var(--border-color);
      background-color: rgba(244, 240, 232, 0.025); text-decoration: none;
      transition: border-color var(--transition-fast), color var(--transition-fast), background-color var(--transition-fast);
    }
    .ed-hash-chip:hover { color: var(--text-primary); border-color: var(--border-color-strong); background-color: var(--bg-surface); }
    .ed-rail-footer { padding: 8px 10px 0; font-family: var(--font-mono); font-size: 0.62rem; color: var(--text-muted); }
  `;
  document.head.appendChild(style);
}
