/**
 * CampusConnect — RBAC Admin & Moderation Console (v5.0.0)
 * js/components/adminModal.js
 *
 * Accessible only to Faculty & Admin roles (RBAC enforced server-side):
 * 1) Analytics & SQLite DB telemetry (KPIs, role counts, SSE streams, applied migrations)
 * 2) Content Moderation Queue (review reports, dismiss or remove posts/comments)
 * 3) Roles & Scholar Verification (Admin-only role switcher + verified scholar toggle)
 */

import { apiClient } from '../services/apiClient.js';
import { state } from '../store/state.js';

const esc = (str) => String(str ?? '')
  .replace(/&/g, '&amp;')
  .replace(/</g, '&lt;')
  .replace(/>/g, '&gt;')
  .replace(/"/g, '&quot;')
  .replace(/'/g, '&#39;');

let adminModalEl = null;

function ensureAdminStyles() {
  if (document.getElementById('admin-console-styles')) return;
  const style = document.createElement('style');
  style.id = 'admin-console-styles';
  style.textContent = `
    .adm-dialog { max-width: 780px; }
    .adm-kpi-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(145px, 1fr)); gap: 10px; margin-bottom: 14px; }
    .adm-kpi { border: 1px solid var(--border-color); border-radius: var(--radius-md); padding: 12px; background: var(--bg-surface-subtle); }
    .adm-kpi-val { font-family: var(--font-serif); font-size: 1.6rem; line-height: 1.1; color: var(--text-primary); }
    .adm-kpi-label { font-family: var(--font-mono); font-size: 0.65rem; text-transform: uppercase; letter-spacing: 0.05em; color: var(--text-muted); margin-top: 4px; }
    .adm-report-card { border: 1px solid var(--border-color); border-radius: var(--radius-md); padding: 12px; background: var(--bg-surface); margin-bottom: 10px; }
    .adm-table { width: 100%; border-collapse: collapse; font-size: var(--font-xs); }
    .adm-table th, .adm-table td { text-align: left; padding: 8px 10px; border-bottom: 1px solid var(--border-color-light); vertical-align: middle; }
    .adm-table th { font-family: var(--font-mono); font-size: 0.65rem; text-transform: uppercase; color: var(--text-muted); }
    .adm-migration-pill { display: inline-block; font-family: var(--font-mono); font-size: 0.66rem; padding: 3px 8px; border-radius: 999px; border: 1px solid var(--border-color); background: var(--bg-surface); margin: 3px 4px 0 0; }
    .adm-role-badge-admin { background: rgba(255,77,45,0.16); color: var(--color-primary); border: 1px solid rgba(255,77,45,0.35); }
    .adm-role-badge-faculty { background: rgba(59,130,246,0.16); color: #60a5fa; border: 1px solid rgba(59,130,246,0.35); }
    .adm-role-badge-student { background: var(--bg-surface); color: var(--text-secondary); border: 1px solid var(--border-color); }
  `;
  document.head.appendChild(style);
}

export function openAdminConsoleModal(initialTab = 'analytics') {
  ensureAdminStyles();
  if (!adminModalEl) {
    adminModalEl = document.createElement('div');
    adminModalEl.className = 'modal-backdrop';
    adminModalEl.id = 'adminConsoleModal';
    adminModalEl.setAttribute('role', 'dialog');
    adminModalEl.setAttribute('aria-modal', 'true');
    adminModalEl.setAttribute('aria-label', 'Admin and Moderation Console');
    document.body.appendChild(adminModalEl);

    adminModalEl.addEventListener('click', (e) => {
      if (e.target === adminModalEl) closeModal();
    });
  }

  let activeTab = initialTab;
  let statusMsg = '';
  let statusType = 'ok';
  let analytics = null;
  let reports = [];
  let reportFilter = 'pending';

  const closeModal = () => {
    adminModalEl.classList.remove('open');
    document.body.classList.remove('modal-open');
  };

  const loadData = async () => {
    if (!state.backendConnected) return;
    if (activeTab === 'analytics') {
      const res = await apiClient.getAdminAnalytics();
      if (res && res.ok) analytics = res.data;
      else if (res && res.status === 403) {
        statusMsg = 'Access denied. Admin or Faculty role required.';
        statusType = 'err';
      }
    } else if (activeTab === 'reports') {
      const res = await apiClient.getAdminReports(reportFilter);
      if (res && res.ok && Array.isArray(res.data)) reports = res.data;
    }
    render();
  };

  const render = () => {
    const currentUser = state.getCurrentUser();
    const isAdmin = currentUser && String(currentUser.role).toLowerCase() === 'admin';
    const isMod = currentUser && (isAdmin || String(currentUser.role).toLowerCase() === 'faculty');
    const users = (state.data && Array.isArray(state.data.users)) ? state.data.users : [];

    const statusHtml = statusMsg
      ? `<div class="sec-status ${statusType}">${esc(statusMsg)}</div>`
      : '';

    let bodyHtml = '';
    if (!isMod) {
      bodyHtml = `<div class="sec-status err">Your current account role (${esc(currentUser?.role || 'Student')}) does not have access to moderation tools. Sign in as Harry Thorne (Admin) or Elena Rostova (Faculty).</div>`;
    } else if (activeTab === 'analytics') {
      const dbInfo = analytics?.database || { engine: 'SQLite (EF Core 10)', walMode: true, sizeBytes: 0, migrations: [] };
      const sizeKb = dbInfo.sizeBytes ? (dbInfo.sizeBytes / 1024).toFixed(1) + ' KB' : '—';
      bodyHtml = `
        ${statusHtml}
        ${!analytics ? `<div class="font-xs text-muted p-4 text-center">${state.backendConnected ? 'Loading live analytics...' : 'Connect to the live .NET 10 backend to inspect analytics.'}</div>` : `
          <div class="adm-kpi-grid">
            <div class="adm-kpi"><div class="adm-kpi-val">${analytics.totalUsers}</div><div class="adm-kpi-label">Total Users (${analytics.roleBreakdown?.admin || 0}A / ${analytics.roleBreakdown?.faculty || 0}F / ${analytics.roleBreakdown?.student || 0}S)</div></div>
            <div class="adm-kpi"><div class="adm-kpi-val">${analytics.totalPosts}</div><div class="adm-kpi-label">Posts &middot; ${analytics.totalComments} Comments</div></div>
            <div class="adm-kpi"><div class="adm-kpi-val">${analytics.activeSseConnections}</div><div class="adm-kpi-label">Live SSE Streams</div></div>
            <div class="adm-kpi"><div class="adm-kpi-val">${analytics.pendingReports}</div><div class="adm-kpi-label">Pending Reports</div></div>
            <div class="adm-kpi"><div class="adm-kpi-val">${analytics.verifiedScholars}</div><div class="adm-kpi-label">Verified Scholars</div></div>
            <div class="adm-kpi"><div class="adm-kpi-val">${analytics.totalUploads}</div><div class="adm-kpi-label">Uploaded Artifacts</div></div>
            <div class="adm-kpi"><div class="adm-kpi-val">${analytics.twoFactorEnabledUsers}</div><div class="adm-kpi-label">2FA Protected</div></div>
            <div class="adm-kpi"><div class="adm-kpi-val">$${Number(analytics.orderVolumeUsd || 0).toFixed(0)}</div><div class="adm-kpi-label">Market Volume (${analytics.totalOrders})</div></div>
          </div>

          <div class="sec-box">
            <div class="font-sm font-weight-semibold">Database Telemetry &amp; Applied Migrations</div>
            <div class="font-xs text-secondary mt-1">
              Engine: <strong>${esc(dbInfo.engine)}</strong> &bull;
              WAL Mode: <strong>${dbInfo.walMode ? 'Enabled' : 'Off'}</strong> &bull;
              Disk Size: <strong>${esc(sizeKb)}</strong>
            </div>
            <div class="mt-2">
              ${(dbInfo.migrations || []).map((m) => `<span class="adm-migration-pill">&#10003; ${esc(m)}</span>`).join('')}
            </div>
          </div>

          <div class="sec-box">
            <div class="font-sm font-weight-semibold mb-2">Most Active Courses</div>
            <div class="flex flex-wrap gap-2">
              ${(analytics.topCourses || []).map((c) => `<span class="badge badge-course">${esc(c.courseCode)}: ${c.count} post${c.count === 1 ? '' : 's'}</span>`).join('') || '<span class="font-xs text-muted">No posts yet</span>'}
            </div>
          </div>
        `}
      `;
    } else if (activeTab === 'reports') {
      bodyHtml = `
        ${statusHtml}
        <div class="flex items-center justify-between gap-2 mb-3 flex-wrap">
          <div class="flex gap-1">
            ${['pending', 'resolved', 'dismissed', 'all'].map((st) => `
              <button type="button" class="btn btn-xs ${reportFilter === st ? 'btn-primary' : 'btn-outline'} adm-rep-filter" data-status="${st}">${st[0].toUpperCase() + st.slice(1)}</button>
            `).join('')}
          </div>
          <button type="button" class="btn btn-ghost btn-xs" id="admRefreshReportsBtn">Refresh</button>
        </div>
        ${reports.length === 0
          ? `<div class="sec-box font-xs text-muted text-center">No ${esc(reportFilter)} moderation reports.</div>`
          : reports.map((r) => `
            <div class="adm-report-card">
              <div class="flex items-center justify-between gap-2 flex-wrap">
                <div class="flex items-center gap-2">
                  <span class="badge ${r.status === 'pending' ? 'badge-warning' : (r.status === 'resolved' ? 'badge-success' : 'badge-secondary')} badge-xs">${esc(r.status)}</span>
                  <span class="badge badge-course badge-xs">${esc(r.targetType)}</span>
                  <span class="font-xs text-muted">Reported by <strong>${esc(r.reporterName)}</strong></span>
                </div>
                <span class="font-mono text-muted" style="font-size:0.65rem;">${esc(new Date(r.createdAt).toLocaleString())}</span>
              </div>
              <div class="font-xs font-weight-semibold mt-2">Reason: ${esc(r.reason)}</div>
              <div class="font-xs text-secondary mt-1" style="border-left:2px solid var(--border-color-strong); padding-left:8px;">${esc(r.targetPreview)}</div>
              ${r.status === 'pending' ? `
                <div class="flex gap-2 mt-3">
                  <button type="button" class="btn btn-outline btn-xs adm-resolve-btn" data-id="${esc(r.id)}" data-action="dismiss">Dismiss Report</button>
                  <button type="button" class="btn btn-danger btn-xs adm-resolve-btn" data-id="${esc(r.id)}" data-action="remove_content">Remove ${esc(r.targetType)}</button>
                </div>
              ` : `<div class="font-xs text-muted mt-2">Resolution: ${esc(r.resolutionNote || r.status)}</div>`}
            </div>
          `).join('')}
      `;
    } else {
      bodyHtml = `
        ${statusHtml}
        <div class="sec-box" style="overflow-x:auto;">
          <div class="font-xs text-secondary mb-2">${isAdmin ? 'As Admin, you can change member roles and toggle Verified Scholar badges.' : 'View-only mode: Admin role is required to modify user roles.'}</div>
          <table class="adm-table">
            <thead><tr><th>Member</th><th>Email</th><th>Role</th><th>Verified Scholar</th><th>2FA</th></tr></thead>
            <tbody>
              ${users.map((u) => {
                const role = u.role || 'Student';
                const badgeCls = role === 'Admin' ? 'adm-role-badge-admin' : (role === 'Faculty' ? 'adm-role-badge-faculty' : 'adm-role-badge-student');
                return `
                  <tr>
                    <td><strong>${esc(u.name)}</strong><div class="font-mono text-muted" style="font-size:0.62rem;">${esc(u.studentId || '')}</div></td>
                    <td>${esc(u.email)}</td>
                    <td>
                      ${isAdmin ? `
                        <select class="form-control form-control-sm adm-role-select" data-uid="${esc(u.id)}" style="min-width:105px;">
                          <option value="Student" ${role === 'Student' ? 'selected' : ''}>Student</option>
                          <option value="Faculty" ${role === 'Faculty' ? 'selected' : ''}>Faculty</option>
                          <option value="Admin" ${role === 'Admin' ? 'selected' : ''}>Admin</option>
                        </select>
                      ` : `<span class="badge ${badgeCls} badge-xs">${esc(role)}</span>`}
                    </td>
                    <td>
                      ${isAdmin ? `
                        <button type="button" class="btn btn-xs ${u.isVerifiedScholar ? 'btn-success' : 'btn-outline'} adm-verify-toggle" data-uid="${esc(u.id)}" data-next="${!u.isVerifiedScholar}">
                          ${u.isVerifiedScholar ? '&#10003; Verified' : 'Verify'}
                        </button>
                      ` : (u.isVerifiedScholar ? '<span class="badge badge-success badge-xs">Verified</span>' : '<span class="font-xs text-muted">—</span>')}
                    </td>
                    <td>${u.twoFactorEnabled ? '<span class="badge badge-success badge-xs">On</span>' : '<span class="font-xs text-muted">Off</span>'}</td>
                  </tr>
                `;
              }).join('')}
            </tbody>
          </table>
        </div>
      `;
    }

    adminModalEl.innerHTML = `
      <div class="modal-dialog adm-dialog">
        <div class="modal-header">
          <h3 class="modal-title">Admin &amp; Moderation Console</h3>
          <button type="button" class="modal-close" id="admCloseBtn" aria-label="Close Admin Console">&times;</button>
        </div>
        <div class="modal-body">
          <div class="sec-tabs">
            <button type="button" class="sec-tab ${activeTab === 'analytics' ? 'active' : ''}" data-tab="analytics">Analytics &amp; SQLite</button>
            <button type="button" class="sec-tab ${activeTab === 'reports' ? 'active' : ''}" data-tab="reports">Moderation Queue</button>
            <button type="button" class="sec-tab ${activeTab === 'roles' ? 'active' : ''}" data-tab="roles">Roles &amp; Verification</button>
          </div>
          ${bodyHtml}
        </div>
        <div class="modal-footer">
          <button type="button" class="btn btn-outline btn-sm" id="admDoneBtn">Close</button>
        </div>
      </div>
    `;

    adminModalEl.querySelector('#admCloseBtn')?.addEventListener('click', closeModal);
    adminModalEl.querySelector('#admDoneBtn')?.addEventListener('click', closeModal);

    adminModalEl.querySelectorAll('.sec-tab').forEach((btn) => {
      btn.addEventListener('click', () => {
        activeTab = btn.getAttribute('data-tab');
        statusMsg = '';
        render();
        loadData();
      });
    });

    adminModalEl.querySelectorAll('.adm-rep-filter').forEach((btn) => {
      btn.addEventListener('click', () => {
        reportFilter = btn.getAttribute('data-status');
        loadData();
      });
    });

    adminModalEl.querySelector('#admRefreshReportsBtn')?.addEventListener('click', loadData);

    adminModalEl.querySelectorAll('.adm-resolve-btn').forEach((btn) => {
      btn.addEventListener('click', async () => {
        const id = btn.getAttribute('data-id');
        const action = btn.getAttribute('data-action');
        const res = await apiClient.resolveAdminReport(id, { action });
        if (res && res.ok) {
          statusMsg = action === 'remove_content' ? 'Reported content removed and report resolved.' : 'Report dismissed.';
          statusType = 'ok';
          await loadData();
        } else {
          statusMsg = (res && res.data && res.data.message) || 'Could not resolve report.';
          statusType = 'err';
          render();
        }
      });
    });

    adminModalEl.querySelectorAll('.adm-role-select').forEach((sel) => {
      sel.addEventListener('change', async () => {
        const uid = sel.getAttribute('data-uid');
        const role = sel.value;
        const res = await apiClient.updateUserRole(uid, { role });
        if (res && res.ok && res.data) {
          const idx = state.data.users.findIndex((u) => u.id === uid);
          if (idx > -1) state.data.users[idx] = { ...state.data.users[idx], ...res.data };
          state.saveState();
          statusMsg = `Updated ${res.data.name}'s role to ${res.data.role}.`;
          statusType = 'ok';
          state.publish('auth:changed', state.getCurrentUser());
        } else {
          statusMsg = (res && res.data && res.data.message) || 'Role update failed.';
          statusType = 'err';
        }
        render();
      });
    });

    adminModalEl.querySelectorAll('.adm-verify-toggle').forEach((btn) => {
      btn.addEventListener('click', async () => {
        const uid = btn.getAttribute('data-uid');
        const nextVal = btn.getAttribute('data-next') === 'true';
        const res = await apiClient.updateUserRole(uid, { isVerifiedScholar: nextVal });
        if (res && res.ok && res.data) {
          const idx = state.data.users.findIndex((u) => u.id === uid);
          if (idx > -1) state.data.users[idx] = { ...state.data.users[idx], ...res.data };
          state.saveState();
          statusMsg = `${res.data.name} ${nextVal ? 'verified as Scholar' : 'verification removed'}.`;
          statusType = 'ok';
          state.publish('user:updated', res.data);
        } else {
          statusMsg = (res && res.data && res.data.message) || 'Verification update failed.';
          statusType = 'err';
        }
        render();
      });
    });
  };

  adminModalEl.classList.add('open');
  document.body.classList.add('modal-open');
  render();
  loadData();
}

export default { openAdminConsoleModal };
