/**
 * CampusConnect — Desktop Dual-Edge Hover-Peek & Click-to-Pin Rail Drawers (v4.1.0)
 * js/components/railDrawers.js
 *
 * Strictly scoped to desktop viewports (@media (min-width: 1025px)).
 * Tablet (769px–1024px) and mobile (<= 768px) keep their existing layouts intact.
 */

const LEFT_STORAGE_KEY = 'cc_left_rail_pinned';
const RIGHT_STORAGE_KEY = 'cc_right_rail_pinned';
const DESKTOP_MQ = '(min-width: 1025px)';
const EDGE_ZONE_ENTER_DELAY_MS = 120;
const EDGE_BTN_ENTER_DELAY_MS = 340;
const HOVER_EXIT_DELAY_MS = 170;
const CLOSE_COOLDOWN_MS = 450;

let stateLoaded = false;
let globalListenersBound = false;
let leftPinned = false;
let rightPinned = false;
let leftPeeking = false;
let rightPeeking = false;
let leftEnterTimer = null;
let rightEnterTimer = null;
let leftExitTimer = null;
let rightExitTimer = null;
let leftCooldownUntil = 0;
let rightCooldownUntil = 0;
let lastPointerX = null;
let lastPointerY = null;

function recordPointer(e) {
  if (e && typeof e.clientX === 'number' && typeof e.clientY === 'number') {
    lastPointerX = e.clientX;
    lastPointerY = e.clientY;
  }
}

function safeMatchesHover(el) {
  if (!el || typeof el.matches !== 'function') return false;
  try {
    return el.matches(':hover');
  } catch (e) {
    return false;
  }
}

function isPointerInsideRect(el, pad = 2) {
  if (!el || typeof el.getBoundingClientRect !== 'function' || lastPointerX === null || lastPointerY === null) {
    return false;
  }
  const rect = el.getBoundingClientRect();
  return (
    lastPointerX >= rect.left - pad &&
    lastPointerX <= rect.right + pad &&
    lastPointerY >= rect.top - pad &&
    lastPointerY <= rect.bottom + pad
  );
}

function isPointerInsideRailRegion(side) {
  if (!isDesktopRailViewport() || typeof document === 'undefined') return false;

  const isLeft = side === 'left';
  const btn = document.getElementById(isLeft ? 'leftRailToggleBtn' : 'rightRailToggleBtn');
  const panel = document.querySelector(isLeft ? '.sidebar-left' : '.sidebar-right');
  const zone = document.getElementById(isLeft ? 'leftRailEdgeZone' : 'rightRailEdgeZone');

  if (safeMatchesHover(btn) || safeMatchesHover(panel) || safeMatchesHover(zone)) return true;
  if (isPointerInsideRect(btn, 4)) return true;

  if (lastPointerX === null || lastPointerY === null) return false;
  if (lastPointerY >= 54) {
    const vw = (document.documentElement && document.documentElement.clientWidth) || (typeof window !== 'undefined' && window.innerWidth) || 1280;
    const open = isLeft ? (leftPinned || leftPeeking) : (rightPinned || rightPeeking);
    if (isLeft) {
      const activeWidth = open ? 264 : 26;
      return lastPointerX >= 0 && lastPointerX <= activeWidth;
    }
    const activeWidth = open ? 324 : 26;
    return lastPointerX >= vw - activeWidth && lastPointerX <= vw + 24;
  }
  return false;
}

function readStorageFlag(key) {
  try {
    return typeof sessionStorage !== 'undefined' && sessionStorage.getItem(key) === '1';
  } catch (e) {
    return false;
  }
}

function writeStorageFlag(key, value) {
  try {
    if (typeof sessionStorage === 'undefined') return;
    sessionStorage.setItem(key, value ? '1' : '0');
  } catch (e) {}
}

function loadStoredPinState() {
  if (stateLoaded) return;
  stateLoaded = true;
  leftPinned = readStorageFlag(LEFT_STORAGE_KEY);
  rightPinned = readStorageFlag(RIGHT_STORAGE_KEY);
}

function clearEnterTimer(side) {
  if (side === 'left' && leftEnterTimer !== null) {
    clearTimeout(leftEnterTimer);
    leftEnterTimer = null;
  }
  if (side === 'right' && rightEnterTimer !== null) {
    clearTimeout(rightEnterTimer);
    rightEnterTimer = null;
  }
}

function clearExitTimer(side) {
  if (side === 'left' && leftExitTimer !== null) {
    clearTimeout(leftExitTimer);
    leftExitTimer = null;
  }
  if (side === 'right' && rightExitTimer !== null) {
    clearTimeout(rightExitTimer);
    rightExitTimer = null;
  }
}

function escapeLabel(str) {
  return String(str || '')
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;');
}

export function isDesktopRailViewport() {
  if (typeof window === 'undefined') return false;
  if (typeof window.matchMedia === 'function') {
    return window.matchMedia(DESKTOP_MQ).matches;
  }
  return window.innerWidth >= 1025;
}

export function hasRightRailOnPage() {
  if (typeof document === 'undefined') return false;
  return Boolean(document.querySelector('.sidebar-right'));
}

export function getRightRailLabel() {
  if (typeof document !== 'undefined' && document.getElementById('opportunitiesWidget')) {
    return 'Opportunities';
  }
  if (typeof window !== 'undefined' && window.location) {
    const p = window.location.pathname.toLowerCase();
    if (p.includes('profile.html')) return 'Academic';
    if (p.includes('friends.html')) return 'Network';
    if (p.includes('groups.html')) return 'Cohort';
    if (p.includes('chat.html')) return 'Peer Info';
  }
  return 'Panel';
}

export function syncRailDomState() {
  if (typeof document === 'undefined' || !document.body) return;

  const desktop = isDesktopRailViewport();
  const rightExists = hasRightRailOnPage();
  const rightLabel = getRightRailLabel();

  if (!desktop) {
    leftPeeking = false;
    rightPeeking = false;
    clearEnterTimer('left');
    clearEnterTimer('right');
    clearExitTimer('left');
    clearExitTimer('right');
  }

  const effectiveLeftPinned = desktop && leftPinned;
  const effectiveLeftPeeking = desktop && !leftPinned && leftPeeking;
  const effectiveRightPinned = desktop && rightExists && rightPinned;
  const effectiveRightPeeking = desktop && rightExists && !rightPinned && rightPeeking;

  document.body.classList.toggle('has-right-rail', rightExists);
  document.body.classList.toggle('left-rail-pinned', effectiveLeftPinned);
  document.body.classList.toggle('left-rail-peeking', effectiveLeftPeeking);
  document.body.classList.toggle('right-rail-pinned', effectiveRightPinned);
  document.body.classList.toggle('right-rail-peeking', effectiveRightPeeking);

  const leftBtn = document.getElementById('leftRailToggleBtn');
  if (leftBtn) {
    const open = effectiveLeftPinned || effectiveLeftPeeking;
    leftBtn.classList.toggle('is-pinned', effectiveLeftPinned);
    leftBtn.classList.toggle('is-open', open);
    leftBtn.setAttribute('aria-expanded', open ? 'true' : 'false');
    leftBtn.setAttribute('aria-pressed', effectiveLeftPinned ? 'true' : 'false');
    leftBtn.title = effectiveLeftPinned
      ? 'Click to close Profile panel'
      : 'Hover to glide in · Click to keep Profile open';
  }

  const rightBtn = document.getElementById('rightRailToggleBtn');
  if (rightBtn) {
    const open = effectiveRightPinned || effectiveRightPeeking;
    rightBtn.classList.toggle('hidden', !rightExists);
    rightBtn.classList.toggle('is-pinned', effectiveRightPinned);
    rightBtn.classList.toggle('is-open', open);
    rightBtn.setAttribute('aria-expanded', open ? 'true' : 'false');
    rightBtn.setAttribute('aria-pressed', effectiveRightPinned ? 'true' : 'false');
    rightBtn.setAttribute('aria-label', `Toggle ${rightLabel} Panel`);
    rightBtn.title = effectiveRightPinned
      ? `Click to close ${rightLabel} panel`
      : `Hover to glide in · Click to keep ${rightLabel} open`;
    const labelEl = rightBtn.querySelector('.ed-rail-hamburger-label');
    if (labelEl) labelEl.textContent = rightLabel;
  }

  const rightEdgeZone = document.getElementById('rightRailEdgeZone');
  if (rightEdgeZone) {
    rightEdgeZone.classList.toggle('hidden', !rightExists);
    const rightEdgeBtn = rightEdgeZone.querySelector('#rightRailEdgeBtn');
    if (rightEdgeBtn) {
      rightEdgeBtn.setAttribute('aria-label', `Open and Pin ${rightLabel} Panel`);
      const lbl = rightEdgeBtn.querySelector('.rail-edge-tab-label');
      if (lbl) lbl.textContent = rightLabel;
    }
  }

  const leftBar = document.getElementById('leftRailDrawerBar');
  if (leftBar) {
    leftBar.classList.toggle('is-pinned', effectiveLeftPinned);
    const status = leftBar.querySelector('.rail-drawer-status-text');
    if (status) status.textContent = effectiveLeftPinned ? 'Profile · Pinned' : 'Profile · Peek';
    const pinBtn = document.getElementById('leftRailInlinePinBtn');
    if (pinBtn) pinBtn.classList.toggle('hidden', effectiveLeftPinned);
  }

  const rightBar = document.getElementById('rightRailDrawerBar');
  if (rightBar) {
    rightBar.classList.toggle('is-pinned', effectiveRightPinned);
    const status = rightBar.querySelector('.rail-drawer-status-text');
    if (status) status.textContent = effectiveRightPinned ? `${rightLabel} · Pinned` : `${rightLabel} · Peek`;
    const pinBtn = document.getElementById('rightRailInlinePinBtn');
    if (pinBtn) pinBtn.classList.toggle('hidden', effectiveRightPinned);
  }
}

export function startLeftPeek(delayMs = 0) {
  if (!isDesktopRailViewport() || leftPinned) return;
  if (Date.now() < leftCooldownUntil) return;
  clearExitTimer('left');
  if (leftPeeking) return;
  if (delayMs > 0) {
    if (leftEnterTimer !== null) return;
    leftEnterTimer = setTimeout(() => {
      leftEnterTimer = null;
      if (isDesktopRailViewport() && !leftPinned && Date.now() >= leftCooldownUntil) {
        leftPeeking = true;
        syncRailDomState();
      }
    }, delayMs);
    return;
  }
  clearEnterTimer('left');
  leftPeeking = true;
  syncRailDomState();
}

export function scheduleLeftPeekEnd() {
  if (!isDesktopRailViewport() || leftPinned) return;
  clearEnterTimer('left');
  clearExitTimer('left');
  leftExitTimer = setTimeout(() => {
    leftExitTimer = null;
    if (isPointerInsideRailRegion('left')) return;
    if (!leftPinned && leftPeeking) {
      leftPeeking = false;
      syncRailDomState();
    }
  }, HOVER_EXIT_DELAY_MS);
}

export function pinLeftRail() {
  if (!isDesktopRailViewport()) return;
  clearEnterTimer('left');
  clearExitTimer('left');
  leftCooldownUntil = 0;
  leftPinned = true;
  leftPeeking = false;
  writeStorageFlag(LEFT_STORAGE_KEY, true);
  syncRailDomState();
}

export function closeLeftRail() {
  clearEnterTimer('left');
  clearExitTimer('left');
  leftPinned = false;
  leftPeeking = false;
  leftCooldownUntil = Date.now() + CLOSE_COOLDOWN_MS;
  writeStorageFlag(LEFT_STORAGE_KEY, false);
  syncRailDomState();
}

export function toggleLeftRailPin() {
  if (!isDesktopRailViewport()) return;
  if (leftPinned) {
    closeLeftRail();
  } else {
    pinLeftRail();
  }
}

export function startRightPeek(delayMs = 0) {
  if (!isDesktopRailViewport() || !hasRightRailOnPage() || rightPinned) return;
  if (Date.now() < rightCooldownUntil) return;
  clearExitTimer('right');
  if (rightPeeking) return;
  if (delayMs > 0) {
    if (rightEnterTimer !== null) return;
    rightEnterTimer = setTimeout(() => {
      rightEnterTimer = null;
      if (isDesktopRailViewport() && hasRightRailOnPage() && !rightPinned && Date.now() >= rightCooldownUntil) {
        rightPeeking = true;
        syncRailDomState();
      }
    }, delayMs);
    return;
  }
  clearEnterTimer('right');
  rightPeeking = true;
  syncRailDomState();
}

export function scheduleRightPeekEnd() {
  if (!isDesktopRailViewport() || rightPinned) return;
  clearEnterTimer('right');
  clearExitTimer('right');
  rightExitTimer = setTimeout(() => {
    rightExitTimer = null;
    if (isPointerInsideRailRegion('right')) return;
    if (!rightPinned && rightPeeking) {
      rightPeeking = false;
      syncRailDomState();
    }
  }, HOVER_EXIT_DELAY_MS);
}

export function pinRightRail() {
  if (!isDesktopRailViewport() || !hasRightRailOnPage()) return;
  clearEnterTimer('right');
  clearExitTimer('right');
  rightCooldownUntil = 0;
  rightPinned = true;
  rightPeeking = false;
  writeStorageFlag(RIGHT_STORAGE_KEY, true);
  syncRailDomState();
}

export function closeRightRail() {
  clearEnterTimer('right');
  clearExitTimer('right');
  rightPinned = false;
  rightPeeking = false;
  rightCooldownUntil = Date.now() + CLOSE_COOLDOWN_MS;
  writeStorageFlag(RIGHT_STORAGE_KEY, false);
  syncRailDomState();
}

export function toggleRightRailPin() {
  if (!isDesktopRailViewport() || !hasRightRailOnPage()) return;
  if (rightPinned) {
    closeRightRail();
  } else {
    pinRightRail();
  }
}

function ensureEdgeHoverZones() {
  if (typeof document === 'undefined' || !document.body) return;

  if (!document.getElementById('leftRailEdgeZone')) {
    const leftZone = document.createElement('div');
    leftZone.id = 'leftRailEdgeZone';
    leftZone.className = 'rail-edge-zone rail-edge-zone--left';
    leftZone.innerHTML = `
      <button type="button" class="rail-edge-tab rail-edge-tab--left" id="leftRailEdgeBtn" aria-label="Open and Pin Profile Panel" title="Hover to glide in · Click to keep open">
        <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" aria-hidden="true">
          <line x1="4" x2="20" y1="7" y2="7"></line>
          <line x1="4" x2="20" y1="12" y2="12"></line>
          <line x1="4" x2="20" y1="17" y2="17"></line>
        </svg>
        <span class="rail-edge-tab-label">Profile</span>
      </button>
    `;
    leftZone.addEventListener('mouseenter', (e) => {
      recordPointer(e);
      startLeftPeek(EDGE_ZONE_ENTER_DELAY_MS);
    });
    leftZone.addEventListener('mouseleave', (e) => {
      recordPointer(e);
      leftCooldownUntil = 0;
      if (!leftPeeking || !isPointerInsideRailRegion('left')) {
        scheduleLeftPeekEnd();
      }
    });
    const leftEdgeBtn = leftZone.querySelector('#leftRailEdgeBtn');
    if (leftEdgeBtn) {
      leftEdgeBtn.addEventListener('mouseenter', (e) => {
        recordPointer(e);
        if (!leftPeeking && !leftPinned) {
          clearEnterTimer('left');
          startLeftPeek(EDGE_BTN_ENTER_DELAY_MS);
        }
      });
      leftEdgeBtn.addEventListener('pointerdown', (e) => {
        recordPointer(e);
        e.preventDefault();
        e.stopPropagation();
        pinLeftRail();
      });
      leftEdgeBtn.addEventListener('click', (e) => {
        recordPointer(e);
        e.preventDefault();
        e.stopPropagation();
        pinLeftRail();
      });
    }
    document.body.appendChild(leftZone);
  }

  if (!document.getElementById('rightRailEdgeZone')) {
    const rightLabel = escapeLabel(getRightRailLabel());
    const rightZone = document.createElement('div');
    rightZone.id = 'rightRailEdgeZone';
    rightZone.className = `rail-edge-zone rail-edge-zone--right ${hasRightRailOnPage() ? '' : 'hidden'}`;
    rightZone.innerHTML = `
      <button type="button" class="rail-edge-tab rail-edge-tab--right" id="rightRailEdgeBtn" aria-label="Open and Pin ${rightLabel} Panel" title="Hover to glide in · Click to keep open">
        <span class="rail-edge-dot" aria-hidden="true"></span>
        <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" aria-hidden="true">
          <line x1="4" x2="20" y1="7" y2="7"></line>
          <line x1="4" x2="20" y1="12" y2="12"></line>
          <line x1="4" x2="20" y1="17" y2="17"></line>
        </svg>
        <span class="rail-edge-tab-label">${rightLabel}</span>
      </button>
    `;
    rightZone.addEventListener('mouseenter', (e) => {
      recordPointer(e);
      startRightPeek(EDGE_ZONE_ENTER_DELAY_MS);
    });
    rightZone.addEventListener('mouseleave', (e) => {
      recordPointer(e);
      rightCooldownUntil = 0;
      if (!rightPeeking || !isPointerInsideRailRegion('right')) {
        scheduleRightPeekEnd();
      }
    });
    const rightEdgeBtn = rightZone.querySelector('#rightRailEdgeBtn');
    if (rightEdgeBtn) {
      rightEdgeBtn.addEventListener('mouseenter', (e) => {
        recordPointer(e);
        if (!rightPeeking && !rightPinned) {
          clearEnterTimer('right');
          startRightPeek(EDGE_BTN_ENTER_DELAY_MS);
        }
      });
      rightEdgeBtn.addEventListener('pointerdown', (e) => {
        recordPointer(e);
        e.preventDefault();
        e.stopPropagation();
        pinRightRail();
      });
      rightEdgeBtn.addEventListener('click', (e) => {
        recordPointer(e);
        e.preventDefault();
        e.stopPropagation();
        pinRightRail();
      });
    }
    document.body.appendChild(rightZone);
  }
}

function buildDrawerBar(idPrefix, statusLabel, pinTitle, closeLabel) {
  const bar = document.createElement('div');
  bar.id = `${idPrefix}RailDrawerBar`;
  bar.className = 'rail-drawer-bar';
  bar.innerHTML = `
    <div class="rail-drawer-status">
      <span class="rail-drawer-status-dot" aria-hidden="true"></span>
      <span class="rail-drawer-status-text">${escapeLabel(statusLabel)}</span>
    </div>
    <div class="rail-drawer-actions">
      <button type="button" class="rail-ctrl-btn rail-ctrl-btn--pin" id="${idPrefix}RailInlinePinBtn" title="${escapeLabel(pinTitle)}" aria-label="${escapeLabel(pinTitle)}">Pin</button>
      <button type="button" class="rail-ctrl-btn rail-ctrl-btn--close" id="${idPrefix}RailCloseBtn" title="${escapeLabel(closeLabel)}" aria-label="${escapeLabel(closeLabel)}">&times; Close</button>
    </div>
  `;
  return bar;
}

function ensureDrawerControlBars() {
  if (typeof document === 'undefined') return;

  const leftRail = document.querySelector('.sidebar-left');
  if (leftRail) {
    if (!leftRail.dataset.railHoverBound) {
      leftRail.dataset.railHoverBound = '1';
      leftRail.addEventListener('mouseenter', (e) => {
        recordPointer(e);
        startLeftPeek();
      });
      leftRail.addEventListener('mouseleave', (e) => {
        recordPointer(e);
        scheduleLeftPeekEnd();
      });
    }
    if (!document.getElementById('leftRailDrawerBar')) {
      const target = leftRail.querySelector('.sidebar-nav') || leftRail;
      const bar = buildDrawerBar('left', 'Profile · Peek', 'Pin Profile panel permanently open', 'Close Profile panel');
      bar.querySelector('#leftRailInlinePinBtn')?.addEventListener('click', (e) => {
        e.preventDefault();
        e.stopPropagation();
        pinLeftRail();
      });
      bar.querySelector('#leftRailCloseBtn')?.addEventListener('click', (e) => {
        e.preventDefault();
        e.stopPropagation();
        closeLeftRail();
      });
      target.insertBefore(bar, target.firstChild);
    }
  }

  const rightRail = document.querySelector('.sidebar-right');
  if (rightRail) {
    if (!rightRail.dataset.railHoverBound) {
      rightRail.dataset.railHoverBound = '1';
      rightRail.addEventListener('mouseenter', (e) => {
        recordPointer(e);
        startRightPeek();
      });
      rightRail.addEventListener('mouseleave', (e) => {
        recordPointer(e);
        scheduleRightPeekEnd();
      });
    }
    if (!document.getElementById('rightRailDrawerBar')) {
      const rightLabel = getRightRailLabel();
      const bar = buildDrawerBar('right', `${rightLabel} · Peek`, `Pin ${rightLabel} panel permanently open`, `Close ${rightLabel} panel`);
      bar.querySelector('#rightRailInlinePinBtn')?.addEventListener('click', (e) => {
        e.preventDefault();
        e.stopPropagation();
        pinRightRail();
      });
      bar.querySelector('#rightRailCloseBtn')?.addEventListener('click', (e) => {
        e.preventDefault();
        e.stopPropagation();
        closeRightRail();
      });
      rightRail.insertBefore(bar, rightRail.firstChild);
    }
  }
}

export function bindNavbarRailTriggers(mountElement) {
  const scope = mountElement || (typeof document !== 'undefined' ? document : null);
  if (!scope) return;

  const leftBtn = scope.querySelector('#leftRailToggleBtn');
  if (leftBtn && !leftBtn.dataset.railBound) {
    leftBtn.dataset.railBound = '1';
    leftBtn.addEventListener('mouseenter', (e) => {
      recordPointer(e);
      startLeftPeek();
    });
    leftBtn.addEventListener('mouseleave', (e) => {
      recordPointer(e);
      leftCooldownUntil = 0;
      scheduleLeftPeekEnd();
    });
    leftBtn.addEventListener('click', (e) => {
      recordPointer(e);
      e.preventDefault();
      e.stopPropagation();
      toggleLeftRailPin();
    });
  }

  const rightBtn = scope.querySelector('#rightRailToggleBtn');
  if (rightBtn && !rightBtn.dataset.railBound) {
    rightBtn.dataset.railBound = '1';
    rightBtn.addEventListener('mouseenter', (e) => {
      recordPointer(e);
      startRightPeek();
    });
    rightBtn.addEventListener('mouseleave', (e) => {
      recordPointer(e);
      rightCooldownUntil = 0;
      scheduleRightPeekEnd();
    });
    rightBtn.addEventListener('click', (e) => {
      recordPointer(e);
      e.preventDefault();
      e.stopPropagation();
      toggleRightRailPin();
    });
  }

  syncRailDomState();
}

function bindGlobalListeners() {
  if (globalListenersBound || typeof window === 'undefined' || typeof document === 'undefined') return;
  globalListenersBound = true;

  const handleViewportChange = () => {
    if (!isDesktopRailViewport()) {
      leftPeeking = false;
      rightPeeking = false;
      clearExitTimer('left');
      clearExitTimer('right');
    }
    syncRailDomState();
  };

  if (typeof window.matchMedia === 'function') {
    const mq = window.matchMedia(DESKTOP_MQ);
    if (typeof mq.addEventListener === 'function') {
      mq.addEventListener('change', handleViewportChange);
    } else if (typeof mq.addListener === 'function') {
      mq.addListener(handleViewportChange);
    }
  }
  const handlePointerMove = (e) => {
    recordPointer(e);
    if (!isDesktopRailViewport()) return;
    if (leftPeeking && !leftPinned) {
      if (isPointerInsideRailRegion('left')) {
        clearExitTimer('left');
      } else if (leftExitTimer === null) {
        scheduleLeftPeekEnd();
      }
    }
    if (rightPeeking && !rightPinned) {
      if (isPointerInsideRailRegion('right')) {
        clearExitTimer('right');
      } else if (rightExitTimer === null) {
        scheduleRightPeekEnd();
      }
    }
  };

  document.addEventListener('pointermove', handlePointerMove, { passive: true });
  document.addEventListener('mousemove', handlePointerMove, { passive: true });
  document.addEventListener('mouseleave', () => {
    lastPointerX = null;
    lastPointerY = null;
    scheduleLeftPeekEnd();
    scheduleRightPeekEnd();
  });

  window.addEventListener('resize', handleViewportChange);

  document.addEventListener('keydown', (e) => {
    if (e.key !== 'Escape' || !isDesktopRailViewport()) return;
    let changed = false;
    if (!leftPinned && leftPeeking) {
      leftPeeking = false;
      clearEnterTimer('left');
      clearExitTimer('left');
      changed = true;
    }
    if (!rightPinned && rightPeeking) {
      rightPeeking = false;
      clearEnterTimer('right');
      clearExitTimer('right');
      changed = true;
    }
    if (changed) syncRailDomState();
  });
}

export function initDesktopRailDrawers() {
  if (typeof document === 'undefined') return;
  loadStoredPinState();
  bindGlobalListeners();
  ensureEdgeHoverZones();
  ensureDrawerControlBars();
  syncRailDomState();
}
