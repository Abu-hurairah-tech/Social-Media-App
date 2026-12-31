/**
 * CampusConnect — Global Command Palette (⌘K / Ctrl+K)
 * js/components/commandPalette.js
 */

import { state } from '../store/state.js';
import { apiClient } from '../services/apiClient.js';
import { openOpportunitiesModal } from './opportunitiesModal.js';
import { openSecurityCenterModal } from './securityModal.js';

let paletteEl = null;
let keyListenerAttached = false;
let currentBase = '';
let selectedIndex = 0;
let activeItems = [];
let searchTimer = null;

const esc = (str) => String(str ?? '')
  .replace(/&/g, '&amp;')
  .replace(/</g, '&lt;')
  .replace(/>/g, '&gt;')
  .replace(/"/g, '&quot;');

function ensurePaletteStyles() {
  if (typeof document === 'undefined' || document.getElementById('cmd-palette-styles')) return;
  const style = document.createElement('style');
  style.id = 'cmd-palette-styles';
  style.textContent = `
    .cmdk-backdrop {
      position: fixed; inset: 0; z-index: calc(var(--z-index-modal) + 20);
      background: rgba(8, 7, 6, 0.72);
      backdrop-filter: blur(8px); -webkit-backdrop-filter: blur(8px);
      display: none; align-items: flex-start; justify-content: center;
      padding: 12vh 16px 24px;
    }
    .cmdk-backdrop.open { display: flex; animation: cmdkFade 160ms var(--ease-editorial); }
    @keyframes cmdkFade { from { opacity: 0; } to { opacity: 1; } }
    .cmdk-dialog {
      width: 100%; max-width: 580px;
      background: var(--bg-surface);
      border: 1px solid var(--border-color-strong);
      border-radius: 14px;
      box-shadow: var(--shadow-xl);
      overflow: hidden;
      animation: cmdkPop 220ms var(--ease-editorial);
    }
    @keyframes cmdkPop { from { opacity: 0; transform: translateY(-8px) scale(0.985); } to { opacity: 1; transform: translateY(0) scale(1); } }
    .cmdk-input-row {
      display: flex; align-items: center; gap: 10px;
      padding: 14px 16px; border-bottom: 1px solid var(--border-color);
    }
    .cmdk-input-row svg { color: var(--color-primary); flex-shrink: 0; }
    .cmdk-input {
      flex: 1; background: transparent; border: none; outline: none;
      font-family: var(--font-sans); font-size: 0.95rem; color: var(--text-primary);
    }
    .cmdk-input::placeholder { color: var(--text-muted); }
    .cmdk-kbd {
      font-family: var(--font-mono); font-size: 0.65rem; color: var(--text-muted);
      border: 1px solid var(--border-color); border-radius: 4px; padding: 2px 6px;
    }
    .cmdk-list { max-height: 360px; overflow-y: auto; padding: 6px; }
    .cmdk-group-label {
      padding: 8px 10px 4px; font-family: var(--font-mono); font-size: 0.64rem;
      text-transform: uppercase; letter-spacing: 0.08em; color: var(--text-muted);
    }
    .cmdk-item {
      display: flex; align-items: center; justify-content: space-between; gap: 10px;
      width: 100%; padding: 9px 10px; border-radius: 8px;
      color: var(--text-secondary); font-size: 0.85rem; text-decoration: none;
      background: transparent; border: none; cursor: pointer; text-align: left;
      transition: background-color var(--transition-fast), color var(--transition-fast);
    }
    .cmdk-item:hover, .cmdk-item.is-selected {
      background: var(--bg-surface-hover); color: var(--text-primary);
    }
    .cmdk-item.is-selected { box-shadow: inset 2px 0 0 var(--color-primary); }
    .cmdk-item-title { font-weight: 500; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .cmdk-item-meta { font-family: var(--font-mono); font-size: 0.66rem; color: var(--text-muted); flex-shrink: 0; }
    .cmdk-empty { padding: 28px 16px; text-align: center; font-size: 0.82rem; color: var(--text-muted); }
    .cmdk-foot {
      display: flex; align-items: center; justify-content: space-between;
      padding: 8px 14px; border-top: 1px solid var(--border-color);
      background: var(--bg-surface-subtle); font-family: var(--font-mono); font-size: 0.64rem; color: var(--text-muted);
    }
  `;
  document.head.appendChild(style);
}

function getQuickDestinations(base) {
  return [
    { group: 'Navigate', label: 'Showcase Feed', meta: 'G F', run: () => { window.location.href = `${base}index.html`; } },
    { group: 'Navigate', label: 'Scholar Profile', meta: 'G P', run: () => { window.location.href = `${base}pages/profile.html`; } },
    { group: 'Navigate', label: 'Peer Directory', meta: 'G D', run: () => { window.location.href = `${base}pages/friends.html`; } },
    { group: 'Navigate', label: 'Messages', meta: 'G M', run: () => { window.location.href = `${base}pages/chat.html`; } },
    { group: 'Navigate', label: 'Study Cohorts', meta: 'G C', run: () => { window.location.href = `${base}pages/groups.html`; } },
    { group: 'Navigate', label: 'Campus Exchange', meta: 'G E', run: () => { window.location.href = `${base}pages/marketplace.html`; } },
    { group: 'Navigate', label: 'Campaigns / Ads Manager', meta: 'ADS', run: () => { window.location.href = `${base}pages/ads-manager.html`; } },
    { group: 'Navigate', label: 'Billing & Checkout', meta: 'ORD', run: () => { window.location.href = `${base}pages/checkout.html`; } },
    { group: 'Workspace Actions', label: 'Open Opportunities Board', meta: 'MODAL', run: () => openOpportunitiesModal('browse') },
    { group: 'Workspace Actions', label: 'Open Security & 2FA Center', meta: 'MFA', run: () => openSecurityCenterModal('mfa') },
    { group: 'Workspace Actions', label: 'View Saved Posts', meta: 'SAVED', run: () => { window.location.href = `${base}index.html?filter=saved`; } },
    { group: 'Workspace Actions', label: 'Sign In / Switch Account', meta: 'AUTH', run: () => { window.location.href = `${base}pages/auth.html`; } }
  ];
}

function renderList(query, searchData = null) {
  const listEl = paletteEl?.querySelector('#cmdkList');
  if (!listEl) return;

  const q = (query || '').trim().toLowerCase();
  const items = [];

  if (!q) {
    items.push(...getQuickDestinations(currentBase));
  } else {
    getQuickDestinations(currentBase)
      .filter((d) => d.label.toLowerCase().includes(q) || d.meta.toLowerCase().includes(q))
      .forEach((d) => items.push(d));

    const data = searchData || {
      users: (state.data.users || []).filter((u) => (u.name || '').toLowerCase().includes(q) || (u.major || '').toLowerCase().includes(q)),
      posts: (state.data.posts || []).filter((p) => (p.title || '').toLowerCase().includes(q) || (p.courseCode || '').toLowerCase().includes(q)),
      groups: (state.data.groups || []).filter((g) => (g.name || '').toLowerCase().includes(q)),
      opportunities: (state.data.opportunities || []).filter((o) => (o.title || '').toLowerCase().includes(q) || (o.organization || '').toLowerCase().includes(q))
    };

    (data.users || []).slice(0, 4).forEach((u) => items.push({
      group: 'Scholars',
      label: u.name,
      meta: u.studentId || u.major || 'Scholar',
      run: () => { window.location.href = `${currentBase}pages/profile.html?userId=${encodeURIComponent(u.id)}`; }
    }));

    (data.posts || []).slice(0, 4).forEach((p) => items.push({
      group: 'Coursework',
      label: p.title || 'Coursework Note',
      meta: p.courseCode || 'POST',
      run: () => { window.location.href = `${currentBase}index.html?filter=${encodeURIComponent(p.courseCode || '')}`; }
    }));

    (data.opportunities || []).slice(0, 3).forEach((o) => items.push({
      group: 'Opportunities',
      label: o.title,
      meta: o.type || 'ROLE',
      run: () => openOpportunitiesModal('browse')
    }));

    (data.groups || []).slice(0, 3).forEach((g) => items.push({
      group: 'Cohorts',
      label: g.name,
      meta: g.code || 'GRP',
      run: () => { window.location.href = `${currentBase}pages/groups.html`; }
    }));
  }

  activeItems = items;
  if (selectedIndex >= items.length) selectedIndex = 0;

  if (items.length === 0) {
    listEl.innerHTML = `<div class="cmdk-empty">No matches for "${esc(query)}".</div>`;
    return;
  }

  let html = '';
  let lastGroup = '';
  items.forEach((item, idx) => {
    if (item.group !== lastGroup) {
      lastGroup = item.group;
      html += `<div class="cmdk-group-label">${esc(item.group)}</div>`;
    }
    html += `
      <button type="button" class="cmdk-item ${idx === selectedIndex ? 'is-selected' : ''}" data-idx="${idx}">
        <span class="cmdk-item-title">${esc(item.label)}</span>
        <span class="cmdk-item-meta">${esc(item.meta)}</span>
      </button>
    `;
  });

  listEl.innerHTML = html;
  listEl.querySelectorAll('.cmdk-item').forEach((btn) => {
    btn.addEventListener('click', () => {
      const idx = Number(btn.getAttribute('data-idx'));
      const chosen = activeItems[idx];
      closeCommandPalette();
      if (chosen && typeof chosen.run === 'function') chosen.run();
    });
  });
}

export function closeCommandPalette() {
  if (paletteEl) paletteEl.classList.remove('open');
}

export function openCommandPalette(base = '') {
  if (typeof document === 'undefined') return;
  currentBase = base;
  ensurePaletteStyles();

  if (!paletteEl) {
    paletteEl = document.createElement('div');
    paletteEl.className = 'cmdk-backdrop';
    paletteEl.id = 'commandPaletteModal';
    paletteEl.setAttribute('role', 'dialog');
    paletteEl.setAttribute('aria-modal', 'true');
    paletteEl.setAttribute('aria-label', 'Quick Command Palette');
    paletteEl.innerHTML = `
      <div class="cmdk-dialog">
        <div class="cmdk-input-row">
          <svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
            <circle cx="11" cy="11" r="8"></circle><path d="m21 21-4.3-4.3"></path>
          </svg>
          <input type="text" class="cmdk-input" id="cmdkInput" placeholder="Jump to a page, scholar, course code, or opportunity..." autocomplete="off" />
          <span class="cmdk-kbd">ESC</span>
        </div>
        <div class="cmdk-list" id="cmdkList"></div>
        <div class="cmdk-foot">
          <span>&uarr;&darr; navigate &middot; &crarr; open</span>
          <span>CampusConnect Archive</span>
        </div>
      </div>
    `;
    document.body.appendChild(paletteEl);

    paletteEl.addEventListener('click', (e) => {
      if (e.target === paletteEl) closeCommandPalette();
    });

    const input = paletteEl.querySelector('#cmdkInput');
    input.addEventListener('input', () => {
      selectedIndex = 0;
      const q = input.value.trim();
      clearTimeout(searchTimer);
      renderList(q);
      if (q && state.backendConnected && apiClient && typeof apiClient.search === 'function') {
        searchTimer = setTimeout(async () => {
          const res = await apiClient.search(q);
          if (res && res.ok && res.data) renderList(q, res.data);
        }, 120);
      }
    });

    input.addEventListener('keydown', (e) => {
      if (e.key === 'ArrowDown') {
        e.preventDefault();
        if (activeItems.length) { selectedIndex = (selectedIndex + 1) % activeItems.length; renderList(input.value); }
      } else if (e.key === 'ArrowUp') {
        e.preventDefault();
        if (activeItems.length) { selectedIndex = (selectedIndex - 1 + activeItems.length) % activeItems.length; renderList(input.value); }
      } else if (e.key === 'Enter') {
        e.preventDefault();
        const chosen = activeItems[selectedIndex];
        closeCommandPalette();
        if (chosen && typeof chosen.run === 'function') chosen.run();
      }
    });
  }

  selectedIndex = 0;
  const input = paletteEl.querySelector('#cmdkInput');
  input.value = '';
  paletteEl.classList.add('open');
  renderList('');
  setTimeout(() => input.focus(), 20);
}

export function bindCommandPaletteShortcut(base = '') {
  if (typeof document === 'undefined' || keyListenerAttached) return;
  keyListenerAttached = true;
  document.addEventListener('keydown', (e) => {
    if ((e.metaKey || e.ctrlKey) && String(e.key).toLowerCase() === 'k') {
      e.preventDefault();
      if (paletteEl && paletteEl.classList.contains('open')) closeCommandPalette();
      else openCommandPalette(base);
    } else if (e.key === 'Escape' && paletteEl && paletteEl.classList.contains('open')) {
      closeCommandPalette();
    }
  });
}

export default { openCommandPalette, closeCommandPalette, bindCommandPaletteShortcut };
