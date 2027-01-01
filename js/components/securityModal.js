/**
 * CampusConnect — Security Center Modal (v3.0.0)
 * js/components/securityModal.js
 *
 * Enterprise security panel:
 * 1) Two-Factor Authentication (RFC 6238 TOTP setup, enable, recovery codes, disable)
 * 2) Active Sessions (list & immediate revocation + Change Password)
 * 3) Security Audit Log
 */

import { apiClient } from '../services/apiClient.js';
import { state } from '../store/state.js';
import { generateQrSvg } from '../utils/qrcode.js';

const esc = (str) => String(str ?? '')
  .replace(/&/g, '&amp;')
  .replace(/</g, '&lt;')
  .replace(/>/g, '&gt;')
  .replace(/"/g, '&quot;');

let modalEl = null;

function ensureModalStyles() {
  if (document.getElementById('security-modal-styles')) return;
  const style = document.createElement('style');
  style.id = 'security-modal-styles';
  style.textContent = `
    .sec-modal-dialog { max-width: 640px; }
    .sec-tabs { display: flex; gap: 4px; border-bottom: 1px solid var(--border-color); margin-bottom: var(--space-4); overflow-x: auto; }
    .sec-tab { padding: 10px 14px; font-family: var(--font-mono); font-size: 0.72rem; font-weight: 500; color: var(--text-secondary); background: none; border: none; border-bottom: 2px solid transparent; cursor: pointer; white-space: nowrap; }
    .sec-tab.active { color: var(--text-primary); border-bottom-color: var(--color-primary); }
    .sec-box { border: 1px solid var(--border-color); border-radius: var(--radius-md); padding: var(--space-4); background: var(--bg-surface-subtle); margin-bottom: var(--space-3); }
    .sec-secret { font-family: var(--font-mono); font-size: var(--font-sm); letter-spacing: 0.08em; background: var(--bg-surface); border: 1px dashed var(--border-color-strong); padding: 8px 12px; border-radius: var(--radius-sm); word-break: break-all; }
    .sec-qr-layout { display: flex; gap: 16px; align-items: flex-start; flex-wrap: wrap; margin-top: 10px; }
    .sec-qr-card { background: #ffffff; padding: 10px; border-radius: 10px; border: 1px solid var(--border-color); box-shadow: 0 2px 8px rgba(0, 0, 0, 0.12); flex-shrink: 0; }
    .sec-qr-meta { flex: 1; min-width: 210px; }
    .sec-secret-row { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .sec-secret-row .sec-secret { flex: 1; min-width: 140px; }
    .sec-recovery-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(120px, 1fr)); gap: 8px; margin-top: 8px; }
    .sec-recovery-code { font-family: var(--font-mono); font-size: var(--font-xs); text-align: center; padding: 6px; border-radius: var(--radius-sm); background: var(--bg-surface); border: 1px solid var(--border-color); font-weight: 600; }
    .sec-list-item { display: flex; align-items: center; justify-content: space-between; gap: 12px; padding: 10px 12px; border: 1px solid var(--border-color); border-radius: var(--radius-md); background: var(--bg-surface); margin-bottom: 8px; flex-wrap: wrap; }
    .sec-status { font-size: var(--font-xs); padding: 8px 12px; border-radius: var(--radius-sm); margin-bottom: 10px; }
    .sec-status.ok { background: var(--color-success-bg); color: var(--color-accent); }
    .sec-status.err { background: var(--color-danger-bg); color: var(--color-danger); }
    .sec-audit-table { width: 100%; border-collapse: collapse; font-size: var(--font-xs); }
    .sec-audit-table th, .sec-audit-table td { text-align: left; padding: 8px; border-bottom: 1px solid var(--border-color-light); vertical-align: top; }
    .sec-audit-table th { color: var(--text-muted); font-weight: 600; text-transform: uppercase; font-size: 0.68rem; }
  `;
  document.head.appendChild(style);
}

export function openSecurityCenterModal(initialTab = 'mfa') {
  ensureModalStyles();
  if (!modalEl) {
    modalEl = document.createElement('div');
    modalEl.className = 'modal-backdrop';
    modalEl.id = 'securityCenterModal';
    modalEl.setAttribute('role', 'dialog');
    modalEl.setAttribute('aria-modal', 'true');
    modalEl.setAttribute('aria-label', 'Security Center');
    document.body.appendChild(modalEl);

    modalEl.addEventListener('click', (e) => {
      if (e.target === modalEl) closeModal();
    });
  }

  let activeTab = initialTab;
  let statusMsg = '';
  let statusType = 'ok';
  let pendingSetup = null;
  let lastRecoveryCodes = null;
  let pendingEmailCode = null;
  let sessions = [];
  let auditLogs = [];

  const closeModal = () => {
    modalEl.classList.remove('open');
    document.body.classList.remove('modal-open');
  };

  const loadRemoteData = async () => {
    if (!state.backendConnected) return;
    if (activeTab === 'sessions') {
      const res = await apiClient.getSessions();
      sessions = res && res.ok && Array.isArray(res.data) ? res.data : [];
    } else if (activeTab === 'audit') {
      const res = await apiClient.getAuditLog();
      auditLogs = res && res.ok && Array.isArray(res.data) ? res.data : [];
    }
    render();
  };

  const render = () => {
    const user = state.getCurrentUser();
    const mfaEnabled = Boolean(user && user.twoFactorEnabled);
    const emailVerified = Boolean(user && user.emailVerified);
    const offlineBanner = !state.backendConnected
      ? `<div class="sec-status err">Live ASP.NET Core backend is offline. Start the server on port 5000 to manage live MFA, sessions, and audit logs.</div>`
      : '';
    const statusHtml = statusMsg
      ? `<div class="sec-status ${statusType}">${esc(statusMsg)}</div>`
      : '';

    let tabContent = '';
    if (activeTab === 'mfa') {
      tabContent = `
        ${statusHtml}
        <div class="sec-box">
          <div class="flex items-center justify-between flex-wrap gap-2">
            <div>
              <div class="font-sm font-weight-semibold">University Email Verification</div>
              <div class="font-xs text-secondary mt-1">${esc(user?.email || 'Not set')}</div>
            </div>
            <span class="badge ${emailVerified ? 'badge-success' : 'badge-warning'}">${emailVerified ? 'Verified' : 'Unverified'}</span>
          </div>
          ${!emailVerified ? `
            <div class="mt-3 flex gap-2 flex-wrap items-center">
              <button type="button" class="btn btn-outline btn-xs" id="secSendEmailCodeBtn" ${!state.backendConnected ? 'disabled' : ''}>Send 6-Digit Verification Code</button>
              ${pendingEmailCode ? `<span class="font-xs text-muted">Demo code: <strong class="text-primary">${esc(pendingEmailCode)}</strong></span>` : ''}
            </div>
            <form id="secConfirmEmailForm" class="mt-2 flex gap-2 flex-wrap items-center">
              <input type="text" id="secEmailCodeInput" class="form-control form-control-sm" style="max-width:150px;" placeholder="6-digit code" maxlength="8" required />
              <button type="submit" class="btn btn-primary btn-xs" ${!state.backendConnected ? 'disabled' : ''}>Verify Email</button>
            </form>
          ` : ''}
        </div>
        <div class="sec-box">
          <div class="flex items-center justify-between flex-wrap gap-2">
            <div>
              <div class="font-sm font-weight-semibold">Two-Factor Authentication (RFC 6238 TOTP)</div>
              <div class="font-xs text-secondary mt-1">Protect your academic account with a 6-digit authenticator code and 6 single-use recovery codes.</div>
            </div>
            <span class="badge ${mfaEnabled ? 'badge-success' : 'badge-warning'}">${mfaEnabled ? 'Enabled' : 'Disabled'}</span>
          </div>
          ${!mfaEnabled && !pendingSetup ? `
            <div class="mt-3">
              <button type="button" class="btn btn-primary btn-sm" id="secSetup2faBtn" ${!state.backendConnected ? 'disabled' : ''}>Set Up Authenticator App</button>
            </div>
          ` : ''}
          ${pendingSetup ? `
            <div class="mt-3">
              <div class="font-xs font-weight-semibold">1. Scan this QR code in Google Authenticator, Authy, or Microsoft Authenticator:</div>
              <div class="sec-qr-layout">
                <div class="sec-qr-card" id="secQrCodeContainer">
                  ${(() => {
                    try {
                      const uri = pendingSetup.otpAuthUri || `otpauth://totp/CampusConnect:${encodeURIComponent(user?.email || 'student')}?secret=${encodeURIComponent(pendingSetup.secret)}&issuer=CampusConnect&algorithm=SHA1&digits=6&period=30`;
                      return generateQrSvg(uri, { size: 172, quietZone: 4 });
                    } catch (err) {
                      return `<div class="font-xs text-muted p-2">QR preview unavailable — use the manual key.</div>`;
                    }
                  })()}
                </div>
                <div class="sec-qr-meta">
                  <div class="font-xs text-secondary mb-1">Or enter this setup key manually:</div>
                  <div class="sec-secret-row">
                    <div class="sec-secret" id="secManualSecretText">${esc(pendingSetup.secret)}</div>
                    <button type="button" class="btn btn-outline btn-xs" id="secCopySecretBtn">Copy Key</button>
                  </div>
                  ${pendingSetup.currentCodePreview ? `<div class="font-xs text-muted mt-2">Dev mode code preview: <strong class="text-primary">${esc(pendingSetup.currentCodePreview)}</strong></div>` : ''}
                  <div class="font-xs font-weight-semibold mt-3 mb-1">2. Enter the 6-digit code from your app:</div>
                  <form id="secEnable2faForm" class="flex gap-2 flex-wrap items-center">
                    <input type="text" id="sec2faCodeInput" class="form-control form-control-sm" style="max-width: 160px;" placeholder="000000" maxlength="8" inputmode="numeric" autocomplete="one-time-code" required />
                    <button type="submit" class="btn btn-primary btn-sm">Verify &amp; Enable 2FA</button>
                  </form>
                </div>
              </div>
            </div>
          ` : ''}
          ${lastRecoveryCodes ? `
            <div class="mt-3">
              <div class="font-xs font-weight-semibold text-success">Save these single-use recovery codes:</div>
              <div class="sec-recovery-grid">
                ${lastRecoveryCodes.map((c) => `<div class="sec-recovery-code">${esc(c)}</div>`).join('')}
              </div>
            </div>
          ` : ''}
          ${mfaEnabled ? `
            <form id="secDisable2faForm" class="mt-3 flex gap-2 flex-wrap items-center">
              <input type="password" id="secDisablePwdInput" class="form-control form-control-sm" style="max-width: 220px;" placeholder="Current password or 2FA code" required />
              <button type="submit" class="btn btn-outline btn-sm text-danger">Disable 2FA</button>
            </form>
          ` : ''}
        </div>
      `;
    } else if (activeTab === 'sessions') {
      tabContent = `
        ${statusHtml}
        <div class="sec-box">
          <div class="flex items-center justify-between flex-wrap gap-2 mb-3">
            <div class="font-sm font-weight-semibold">Active Server Sessions (${sessions.length})</div>
            <button type="button" class="btn btn-outline btn-sm text-danger" id="secLogoutAllBtn" ${!state.backendConnected ? 'disabled' : ''}>Revoke All Sessions</button>
          </div>
          ${sessions.length === 0
            ? `<div class="font-xs text-muted">No active server sessions found.</div>`
            : sessions.map((s) => `
              <div class="sec-list-item">
                <div>
                  <div class="font-xs font-weight-semibold">${esc(s.userAgent || 'Web Client')} ${s.isCurrent ? '<span class="badge badge-primary badge-xs">Current</span>' : ''}</div>
                  <div class="font-xs text-muted">IP: ${esc(s.ipAddress)} &bull; Active ${esc(new Date(s.lastUsedAt).toLocaleString())}</div>
                </div>
                <button type="button" class="btn btn-outline btn-xs text-danger sec-revoke-btn" data-sid="${esc(s.id)}">Revoke</button>
              </div>
            `).join('')}
        </div>
        <div class="sec-box">
          <div class="font-sm font-weight-semibold mb-2">Change Password</div>
          <form id="secChangePwdForm" class="flex-col gap-2">
            <input type="password" id="secCurrPwd" class="form-control form-control-sm" placeholder="Current password" required />
            <input type="password" id="secNewPwd" class="form-control form-control-sm" placeholder="New password (min 6 chars)" minlength="6" required />
            <div class="mt-1"><button type="submit" class="btn btn-primary btn-sm" ${!state.backendConnected ? 'disabled' : ''}>Update Password</button></div>
          </form>
        </div>
      `;
    } else {
      tabContent = `
        ${statusHtml}
        <div class="sec-box" style="overflow-x:auto;">
          <div class="font-sm font-weight-semibold mb-2">Recent Security Events</div>
          ${auditLogs.length === 0
            ? `<div class="font-xs text-muted">No security events recorded yet for this session.</div>`
            : `<table class="sec-audit-table">
                <thead><tr><th>Event</th><th>Details</th><th>IP</th><th>Time</th></tr></thead>
                <tbody>
                  ${auditLogs.map((l) => `
                    <tr>
                      <td><span class="badge badge-secondary badge-xs">${esc(l.eventType)}</span></td>
                      <td>${esc(l.details)}</td>
                      <td><code>${esc(l.ipAddress)}</code></td>
                      <td>${esc(new Date(l.createdAt).toLocaleString())}</td>
                    </tr>
                  `).join('')}
                </tbody>
              </table>`}
        </div>
      `;
    }

    modalEl.innerHTML = `
      <div class="modal-dialog sec-modal-dialog">
        <div class="modal-header">
          <h3 class="modal-title">Security Center</h3>
          <button type="button" class="modal-close" id="secModalClose" aria-label="Close Security Center">&times;</button>
        </div>
        <div class="modal-body">
          ${offlineBanner}
          <div class="sec-tabs">
            <button type="button" class="sec-tab ${activeTab === 'mfa' ? 'active' : ''}" data-tab="mfa">Two-Factor Auth</button>
            <button type="button" class="sec-tab ${activeTab === 'sessions' ? 'active' : ''}" data-tab="sessions">Sessions &amp; Password</button>
            <button type="button" class="sec-tab ${activeTab === 'audit' ? 'active' : ''}" data-tab="audit">Audit Log</button>
          </div>
          ${tabContent}
        </div>
        <div class="modal-footer">
          <button type="button" class="btn btn-outline btn-sm" id="secDoneBtn">Close</button>
        </div>
      </div>
    `;

    modalEl.querySelector('#secModalClose')?.addEventListener('click', closeModal);
    modalEl.querySelector('#secDoneBtn')?.addEventListener('click', closeModal);

    modalEl.querySelectorAll('.sec-tab').forEach((btn) => {
      btn.addEventListener('click', () => {
        activeTab = btn.getAttribute('data-tab');
        statusMsg = '';
        render();
        loadRemoteData();
      });
    });

    modalEl.querySelector('#secSendEmailCodeBtn')?.addEventListener('click', async () => {
      const res = await apiClient.sendEmailVerification();
      if (res && res.ok) {
        pendingEmailCode = res.data.previewCode || null;
        statusMsg = res.data.message || 'Verification code sent.';
        statusType = 'ok';
      } else {
        statusMsg = (res && res.data && res.data.message) || 'Could not send verification code.';
        statusType = 'err';
      }
      render();
    });

    modalEl.querySelector('#secConfirmEmailForm')?.addEventListener('submit', async (e) => {
      e.preventDefault();
      const code = modalEl.querySelector('#secEmailCodeInput')?.value.trim();
      const res = await apiClient.confirmEmailVerification(code);
      if (res && res.ok) {
        pendingEmailCode = null;
        if (user) { user.emailVerified = true; state.saveState(); }
        statusMsg = res.data.message || 'Email verified!';
        statusType = 'ok';
      } else {
        statusMsg = (res && res.data && res.data.message) || 'Invalid verification code.';
        statusType = 'err';
      }
      render();
    });

    modalEl.querySelector('#secSetup2faBtn')?.addEventListener('click', async () => {
      const res = await apiClient.setupTwoFactor();
      if (res && res.ok) {
        pendingSetup = res.data;
        statusMsg = 'Scan the QR code with your authenticator app and enter the 6-digit code to activate 2FA.';
        statusType = 'ok';
      } else {
        statusMsg = (res && res.data && res.data.message) || 'Could not start 2FA setup. Please sign in again.';
        statusType = 'err';
      }
      render();
    });

    modalEl.querySelector('#secCopySecretBtn')?.addEventListener('click', () => {
      const secret = pendingSetup && pendingSetup.secret ? pendingSetup.secret : '';
      if (!secret) return;
      if (navigator.clipboard && typeof navigator.clipboard.writeText === 'function') {
        navigator.clipboard.writeText(secret).catch(() => {});
      }
      const btn = modalEl.querySelector('#secCopySecretBtn');
      if (btn) {
        btn.textContent = 'Copied!';
        setTimeout(() => { btn.textContent = 'Copy Key'; }, 1500);
      }
    });

    modalEl.querySelector('#secEnable2faForm')?.addEventListener('submit', async (e) => {
      e.preventDefault();
      const code = modalEl.querySelector('#sec2faCodeInput')?.value.trim();
      const res = await apiClient.enableTwoFactor(code);
      if (res && res.ok) {
        pendingSetup = null;
        lastRecoveryCodes = res.data.recoveryCodes || [];
        if (user) { user.twoFactorEnabled = true; state.saveState(); }
        statusMsg = res.data.message || 'Two-factor authentication enabled!';
        statusType = 'ok';
      } else {
        statusMsg = (res && res.data && res.data.message) || 'Invalid 6-digit code.';
        statusType = 'err';
      }
      render();
    });

    modalEl.querySelector('#secDisable2faForm')?.addEventListener('submit', async (e) => {
      e.preventDefault();
      const val = modalEl.querySelector('#secDisablePwdInput')?.value.trim();
      const res = await apiClient.disableTwoFactor({ password: val, code: val });
      if (res && res.ok) {
        lastRecoveryCodes = null;
        if (user) { user.twoFactorEnabled = false; state.saveState(); }
        statusMsg = 'Two-factor authentication disabled.';
        statusType = 'ok';
      } else {
        statusMsg = (res && res.data && res.data.message) || 'Verification failed.';
        statusType = 'err';
      }
      render();
    });

    modalEl.querySelectorAll('.sec-revoke-btn').forEach((btn) => {
      btn.addEventListener('click', async () => {
        const sid = btn.getAttribute('data-sid');
        const res = await apiClient.revokeSession(sid);
        if (res && res.ok) {
          statusMsg = 'Session revoked immediately.';
          statusType = 'ok';
          await loadRemoteData();
        } else {
          statusMsg = (res && res.data && res.data.message) || 'Could not revoke session.';
          statusType = 'err';
          render();
        }
      });
    });

    modalEl.querySelector('#secLogoutAllBtn')?.addEventListener('click', async () => {
      const res = await apiClient.logoutAll();
      if (res && res.ok) {
        statusMsg = res.data.message || 'All sessions revoked.';
        statusType = 'ok';
        await loadRemoteData();
      }
    });

    modalEl.querySelector('#secChangePwdForm')?.addEventListener('submit', async (e) => {
      e.preventDefault();
      const curr = modalEl.querySelector('#secCurrPwd')?.value || '';
      const next = modalEl.querySelector('#secNewPwd')?.value || '';
      const res = await apiClient.changePassword(curr, next);
      if (res && res.ok) {
        statusMsg = 'Password updated successfully!';
        statusType = 'ok';
      } else {
        statusMsg = (res && res.data && res.data.message) || 'Password update failed.';
        statusType = 'err';
      }
      render();
    });
  };

  modalEl.classList.add('open');
  document.body.classList.add('modal-open');
  render();
  loadRemoteData();
}

export default { openSecurityCenterModal };
