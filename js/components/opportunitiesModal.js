/**
 * CampusConnect — Research & Internship Opportunities Modal (v3.0.0)
 * js/components/opportunitiesModal.js
 */

import { state } from '../store/state.js';

const esc = (str) => String(str ?? '')
  .replace(/&/g, '&amp;')
  .replace(/</g, '&lt;')
  .replace(/>/g, '&gt;')
  .replace(/"/g, '&quot;');

let oppModalEl = null;

function ensureStyles() {
  if (document.getElementById('opp-modal-styles')) return;
  const style = document.createElement('style');
  style.id = 'opp-modal-styles';
  style.textContent = `
    .opp-modal-dialog { max-width: 720px; }
    .opp-toolbar { display: flex; gap: 8px; flex-wrap: wrap; align-items: center; margin-bottom: var(--space-4); }
    .opp-filter-pill { padding: 5px 12px; font-family: var(--font-mono); font-size: 0.68rem; font-weight: 500; border-radius: var(--radius-md); border: 1px solid var(--border-color); background: transparent; color: var(--text-secondary); cursor: pointer; }
    .opp-filter-pill.active { background: var(--color-primary); color: #fff; border-color: var(--color-primary); }
    .opp-card { border: 1px solid var(--border-color); border-radius: var(--radius-lg); padding: var(--space-4); background: var(--bg-surface-subtle); margin-bottom: var(--space-3); }
    .opp-card-head { display: flex; justify-content: space-between; gap: 12px; align-items: flex-start; flex-wrap: wrap; }
    .opp-title { font-family: var(--font-serif); font-size: 1.25rem; font-weight: 400; letter-spacing: -0.015em; color: var(--text-primary); margin: 0; }
    .opp-meta { font-family: var(--font-mono); font-size: 0.68rem; color: var(--text-secondary); margin-top: 4px; }
    .opp-skills { display: flex; gap: 6px; flex-wrap: wrap; margin-top: 8px; }
    .opp-skill-tag { font-family: var(--font-mono); font-size: 0.64rem; padding: 2px 7px; border-radius: 4px; border: 1px solid var(--border-color); color: var(--text-secondary); }
  `;
  document.head.appendChild(style);
}

export function openOpportunitiesModal(initialTab = 'browse') {
  ensureStyles();
  if (!oppModalEl) {
    oppModalEl = document.createElement('div');
    oppModalEl.className = 'modal-backdrop';
    oppModalEl.id = 'opportunitiesModal';
    oppModalEl.setAttribute('role', 'dialog');
    oppModalEl.setAttribute('aria-modal', 'true');
    oppModalEl.setAttribute('aria-label', 'Opportunities Board');
    document.body.appendChild(oppModalEl);

    oppModalEl.addEventListener('click', (e) => {
      if (e.target === oppModalEl) close();
    });
  }

  let activeTab = initialTab;
  let filterType = 'all';
  let feedback = '';

  const close = () => {
    oppModalEl.classList.remove('open');
    document.body.classList.remove('modal-open');
  };

  const render = () => {
    const user = state.getCurrentUser();
    const uid = user ? user.id : null;
    const opps = state.getOpportunities(filterType);

    const bodyHtml = activeTab === 'post'
      ? `
        <form id="oppCreateForm" class="flex-col gap-3">
          <div class="form-group mb-1">
            <label class="form-label font-xs">Role Title *</label>
            <input type="text" id="oppTitle" class="form-control form-control-sm" placeholder="e.g. Distributed Systems Research Intern" required />
          </div>
          <div class="form-group mb-1">
            <label class="form-label font-xs">Lab / Organization *</label>
            <input type="text" id="oppOrg" class="form-control form-control-sm" placeholder="e.g. Pacific Computing Lab" required />
          </div>
          <div class="flex gap-3 flex-wrap">
            <div class="form-group mb-1 flex-1" style="min-width:140px;">
              <label class="form-label font-xs">Opportunity Type</label>
              <select id="oppType" class="form-control form-control-sm">
                <option value="Internship">Internship</option>
                <option value="Research">Research</option>
                <option value="TA">TA / Fellow</option>
                <option value="Fellowship">Fellowship</option>
              </select>
            </div>
            <div class="form-group mb-1 flex-1" style="min-width:140px;">
              <label class="form-label font-xs">Location</label>
              <input type="text" id="oppLocation" class="form-control form-control-sm" placeholder="Campus / Hybrid" />
            </div>
          </div>
          <div class="flex gap-3 flex-wrap">
            <div class="form-group mb-1 flex-1" style="min-width:140px;">
              <label class="form-label font-xs">Stipend / Credit</label>
              <input type="text" id="oppStipend" class="form-control form-control-sm" placeholder="$25/hr • Paid" />
            </div>
            <div class="form-group mb-1 flex-1" style="min-width:140px;">
              <label class="form-label font-xs">Application Deadline</label>
              <input type="date" id="oppDeadline" class="form-control form-control-sm" />
            </div>
          </div>
          <div class="form-group mb-1">
            <label class="form-label font-xs">Required Skills (comma-separated)</label>
            <input type="text" id="oppSkills" class="form-control form-control-sm" placeholder="Go, Python, ASP.NET Core" />
          </div>
          <div class="form-group mb-1">
            <label class="form-label font-xs">Description</label>
            <textarea id="oppDesc" class="form-control form-control-sm" rows="3" placeholder="Share responsibilities, deliverables, and what applicants will learn..."></textarea>
          </div>
          <div>
            <button type="submit" class="btn btn-primary btn-sm">Publish Opportunity</button>
          </div>
        </form>
      `
      : `
        <div class="opp-toolbar">
          ${['all', 'Research', 'Internship', 'TA', 'Fellowship'].map((t) => `
            <button type="button" class="opp-filter-pill ${filterType === t ? 'active' : ''}" data-type="${t}">${t === 'all' ? 'All Roles' : t}</button>
          `).join('')}
        </div>
        ${feedback ? `<div class="badge badge-success mb-3" style="padding:8px 12px;border-radius:8px;white-space:normal;">${esc(feedback)}</div>` : ''}
        ${opps.length === 0
          ? `<div class="font-sm text-muted text-center p-6">No opportunities match this filter yet.</div>`
          : opps.map((o) => {
            const applied = uid && Array.isArray(o.applicantIds) && o.applicantIds.includes(uid);
            const isOwner = uid && o.postedById === uid;
            return `
              <div class="opp-card">
                <div class="opp-card-head">
                  <div style="flex:1;min-width:200px;">
                    <div class="flex items-center gap-2 flex-wrap mb-1">
                      <span class="badge badge-primary badge-xs">${esc(o.type)}</span>
                      <span class="font-xs text-muted">Deadline: ${esc(o.deadline || 'Open')}</span>
                    </div>
                    <h4 class="opp-title">${esc(o.title)}</h4>
                    <div class="opp-meta">${esc(o.organization)} &bull; ${esc(o.location)} &bull; <strong>${esc(o.stipend)}</strong></div>
                  </div>
                  <div class="flex items-center gap-2">
                    <button type="button" class="btn ${applied ? 'btn-success' : 'btn-primary'} btn-sm opp-apply-btn" data-id="${esc(o.id)}" ${applied ? 'disabled' : ''}>
                      ${applied ? '&#10003; Applied' : 'Easy Apply'}
                    </button>
                    ${isOwner ? `<button type="button" class="btn btn-outline btn-xs text-danger opp-del-btn" data-id="${esc(o.id)}">Remove</button>` : ''}
                  </div>
                </div>
                <p class="font-xs text-secondary mt-2" style="margin-bottom:0;">${esc(o.description)}</p>
                <div class="opp-skills">
                  ${(o.requiredSkills || []).map((s) => `<span class="opp-skill-tag">${esc(s)}</span>`).join('')}
                  <span class="font-xs text-muted" style="margin-left:auto;">${(o.applicantIds || []).length} applicant(s)</span>
                </div>
              </div>
            `;
          }).join('')}
      `;

    oppModalEl.innerHTML = `
      <div class="modal-dialog opp-modal-dialog">
        <div class="modal-header">
          <div>
            <h3 class="modal-title">Research &amp; Internship Board</h3>
            <div class="font-xs text-muted">Verified labs, fellowships, and teaching roles across CampusConnect</div>
          </div>
          <button type="button" class="modal-close" id="oppCloseBtn" aria-label="Close">&times;</button>
        </div>
        <div class="modal-body">
          <div class="flex gap-2 mb-4">
            <button type="button" class="btn ${activeTab === 'browse' ? 'btn-primary' : 'btn-outline'} btn-sm" id="oppTabBrowse">Browse Roles (${state.getOpportunities().length})</button>
            <button type="button" class="btn ${activeTab === 'post' ? 'btn-primary' : 'btn-outline'} btn-sm" id="oppTabPost">+ Post Role</button>
          </div>
          ${bodyHtml}
        </div>
      </div>
    `;

    oppModalEl.querySelector('#oppCloseBtn')?.addEventListener('click', close);
    oppModalEl.querySelector('#oppTabBrowse')?.addEventListener('click', () => { activeTab = 'browse'; feedback = ''; render(); });
    oppModalEl.querySelector('#oppTabPost')?.addEventListener('click', () => { activeTab = 'post'; feedback = ''; render(); });

    oppModalEl.querySelectorAll('.opp-filter-pill').forEach((btn) => {
      btn.addEventListener('click', () => {
        filterType = btn.getAttribute('data-type');
        render();
      });
    });

    oppModalEl.querySelectorAll('.opp-apply-btn').forEach((btn) => {
      btn.addEventListener('click', () => {
        const id = btn.getAttribute('data-id');
        const res = state.applyToOpportunity(id);
        if (res && res.newlyApplied) {
          feedback = `Application sent to ${res.opportunity.organization} for "${res.opportunity.title}"!`;
        }
        render();
      });
    });

    oppModalEl.querySelectorAll('.opp-del-btn').forEach((btn) => {
      btn.addEventListener('click', () => {
        state.deleteOpportunity(btn.getAttribute('data-id'));
        render();
      });
    });

    oppModalEl.querySelector('#oppCreateForm')?.addEventListener('submit', (e) => {
      e.preventDefault();
      const title = oppModalEl.querySelector('#oppTitle').value.trim();
      const organization = oppModalEl.querySelector('#oppOrg').value.trim();
      if (!title || !organization) return;
      const skillsRaw = oppModalEl.querySelector('#oppSkills').value;
      const requiredSkills = skillsRaw.split(',').map((s) => s.trim()).filter(Boolean);
      state.createOpportunity({
        title,
        organization,
        type: oppModalEl.querySelector('#oppType').value,
        location: oppModalEl.querySelector('#oppLocation').value.trim() || 'Campus / Hybrid',
        stipend: oppModalEl.querySelector('#oppStipend').value.trim() || 'Academic Credit',
        deadline: oppModalEl.querySelector('#oppDeadline').value || undefined,
        description: oppModalEl.querySelector('#oppDesc').value.trim(),
        requiredSkills
      });
      activeTab = 'browse';
      filterType = 'all';
      feedback = `Published "${title}" to the campus opportunities board!`;
      render();
    });
  };

  oppModalEl.classList.add('open');
  document.body.classList.add('modal-open');
  render();
}

export default { openOpportunitiesModal };
