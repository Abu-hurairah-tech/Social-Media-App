/**
 * CampusConnect — ASP.NET Core REST API Client (v3.0.0)
 * js/services/apiClient.js
 *
 * Zero-dependency Fetch API client with JWT + rotating refresh token support,
 * session revocation, RFC 6238 TOTP 2FA endpoints, global search, and graceful
 * offline fallback for static/Node.js E2E test sandboxes.
 */

export const AUTH_TOKEN_KEY = 'ACADEMIC_SHOWCASE_AUTH_TOKEN';
export const REFRESH_TOKEN_KEY = 'ACADEMIC_SHOWCASE_REFRESH_TOKEN';
export const AUTH_USER_KEY = 'ACADEMIC_SHOWCASE_AUTH_USER_ID';
export const API_URL_KEY = 'ACADEMIC_SHOWCASE_API_URL';

const getFetch = () => {
  if (typeof fetch === 'function') return fetch;
  if (typeof window !== 'undefined' && typeof window.fetch === 'function') {
    return window.fetch.bind(window);
  }
  return null;
};

const safeStorageGet = (key) => {
  try {
    if (typeof window !== 'undefined' && window.localStorage) {
      return window.localStorage.getItem(key);
    }
  } catch (e) {}
  return null;
};

const safeStorageSet = (key, value) => {
  try {
    if (typeof window !== 'undefined' && window.localStorage) {
      if (value === null || value === undefined || value === '') {
        window.localStorage.removeItem(key);
      } else {
        window.localStorage.setItem(key, String(value));
      }
    }
  } catch (e) {}
};

const fetchWithOptionalTimeout = async (fetchFn, url, options = {}, timeoutMs = 1500) => {
  if (typeof AbortController === 'function') {
    const controller = new AbortController();
    const timer = setTimeout(() => {
      try { controller.abort(); } catch (e) {}
    }, timeoutMs);
    try {
      return await fetchFn(url, { ...options, signal: controller.signal });
    } finally {
      clearTimeout(timer);
    }
  }
  return await fetchFn(url, options);
};

export class CampusApiClient {
  constructor() {
    this.baseUrl = null;
    this.token = safeStorageGet(AUTH_TOKEN_KEY) || null;
    this.refreshToken = safeStorageGet(REFRESH_TOKEN_KEY) || null;
    this.tokenUserId = safeStorageGet(AUTH_USER_KEY) || null;
    this.discovered = false;
    this._refreshInFlight = null;
    this._eventSource = null;
    this._eventUserId = null;
    this.realtimeConnected = false;
  }

  isBrowserSupported() {
    return typeof window !== 'undefined' && getFetch() !== null;
  }

  getToken() {
    if (!this.token) this.token = safeStorageGet(AUTH_TOKEN_KEY);
    return this.token;
  }

  getRefreshToken() {
    if (!this.refreshToken) this.refreshToken = safeStorageGet(REFRESH_TOKEN_KEY);
    return this.refreshToken;
  }

  getTokenUserId() {
    if (!this.tokenUserId) this.tokenUserId = safeStorageGet(AUTH_USER_KEY);
    return this.tokenUserId;
  }

  setToken(token, userId = null, refreshToken = undefined) {
    this.token = token || null;
    safeStorageSet(AUTH_TOKEN_KEY, this.token);
    if (userId !== null && userId !== undefined) {
      this.tokenUserId = String(userId);
      safeStorageSet(AUTH_USER_KEY, this.tokenUserId);
    }
    if (refreshToken !== undefined) {
      this.refreshToken = refreshToken || null;
      safeStorageSet(REFRESH_TOKEN_KEY, this.refreshToken);
    }
  }

  clearToken() {
    this.token = null;
    this.refreshToken = null;
    this.tokenUserId = null;
    safeStorageSet(AUTH_TOKEN_KEY, null);
    safeStorageSet(REFRESH_TOKEN_KEY, null);
    safeStorageSet(AUTH_USER_KEY, null);
  }

  async discoverBaseUrl(force = false) {
    if (!this.isBrowserSupported()) return null;
    if (this.discovered && this.baseUrl !== null && !force) return this.baseUrl;

    const fetchFn = getFetch();
    const candidates = [];

    if (typeof window !== 'undefined' && window.CAMPUS_API_BASE_URL) {
      candidates.push(String(window.CAMPUS_API_BASE_URL).replace(/\/+$/, ''));
    }
    const storedUrl = safeStorageGet(API_URL_KEY);
    if (storedUrl) candidates.push(String(storedUrl).replace(/\/+$/, ''));

    if (typeof window !== 'undefined' && window.location && /^https?:/i.test(window.location.protocol)) {
      candidates.push('');
    }
    candidates.push('http://localhost:5000');

    const uniqueCandidates = [];
    candidates.forEach((c) => {
      if (!uniqueCandidates.includes(c)) uniqueCandidates.push(c);
    });

    for (const candidate of uniqueCandidates) {
      try {
        const res = await fetchWithOptionalTimeout(fetchFn, `${candidate}/api/health`, {
          method: 'GET',
          headers: { Accept: 'application/json' }
        }, 1500);
        if (res && res.ok) {
          const data = await res.json();
          if (data && data.status === 'healthy') {
            this.baseUrl = candidate;
            this.discovered = true;
            return candidate;
          }
        }
      } catch (e) {}
    }

    this.discovered = true;
    this.baseUrl = null;
    return null;
  }

  async checkHealth(force = false) {
    if (!this.isBrowserSupported()) return null;
    const base = await this.discoverBaseUrl(force);
    if (base === null) return null;

    try {
      const res = await fetchWithOptionalTimeout(getFetch(), `${base}/api/health`, {
        method: 'GET',
        headers: { Accept: 'application/json' }
      }, 2000);
      if (!res || !res.ok) return null;
      return await res.json();
    } catch (e) {
      return null;
    }
  }

  async tryRefreshSession() {
    const rt = this.getRefreshToken();
    if (!rt || this.baseUrl === null) return false;
    if (this._refreshInFlight) return this._refreshInFlight;

    this._refreshInFlight = (async () => {
      try {
        const res = await getFetch()(`${this.baseUrl}/api/auth/refresh`, {
          method: 'POST',
          headers: { Accept: 'application/json', 'Content-Type': 'application/json' },
          body: JSON.stringify({ refreshToken: rt })
        });
        if (!res || !res.ok) {
          this.clearToken();
          return false;
        }
        const data = await res.json();
        if (data && data.token) {
          const resolvedId = data.user && data.user.id ? data.user.id : this.getTokenUserId();
          this.setToken(data.token, resolvedId, data.refreshToken || null);
          return true;
        }
        return false;
      } catch (e) {
        return false;
      } finally {
        this._refreshInFlight = null;
      }
    })();

    return this._refreshInFlight;
  }

  async request(method, path, body = undefined, currentUserId = null, isRetry = false) {
    if (!this.isBrowserSupported()) return null;
    if (!this.discovered) await this.discoverBaseUrl();
    if (this.baseUrl === null) return null;

    const headers = { Accept: 'application/json' };
    const token = this.getToken();
    const tokenOwner = this.getTokenUserId();
    if (token && tokenOwner && currentUserId && String(tokenOwner) !== String(currentUserId)) {
      this.clearToken();
    }

    const activeToken = this.getToken();
    if (activeToken) headers.Authorization = `Bearer ${activeToken}`;
    if (currentUserId) headers['X-Campus-User-Id'] = String(currentUserId);

    const fetchOptions = { method, headers };
    if (body !== undefined && method !== 'GET' && method !== 'HEAD') {
      headers['Content-Type'] = 'application/json';
      fetchOptions.body = JSON.stringify(body);
    }

    try {
      const res = await getFetch()(`${this.baseUrl}${path}`, fetchOptions);
      if (!res) return null;

      // Auto-rotate refresh token once on 401 for non-auth endpoints
      if (res.status === 401 && !isRetry && !path.startsWith('/api/auth/login') && !path.startsWith('/api/auth/refresh') && !path.startsWith('/api/auth/logout')) {
        const refreshed = await this.tryRefreshSession();
        if (refreshed) {
          return await this.request(method, path, body, currentUserId, true);
        }
      }

      let data = null;
      try {
        data = await res.json();
      } catch (e) {
        data = null;
      }

      if (!res.ok) return { ok: false, status: res.status, data };
      return { ok: true, status: res.status, data };
    } catch (e) {
      return null;
    }
  }

  async bootstrap(currentUserId = null) {
    const res = await this.request('GET', '/api/bootstrap', undefined, currentUserId);
    return res && res.ok ? res.data : null;
  }

  async login(identifier, password, twoFactorCode = null) {
    const payload = { identifier, password };
    if (twoFactorCode) payload.twoFactorCode = twoFactorCode;
    return await this.request('POST', '/api/auth/login', payload);
  }

  async register(userData) {
    return await this.request('POST', '/api/auth/register', userData);
  }

  async logoutServer() {
    const rt = this.getRefreshToken();
    const res = await this.request('POST', '/api/auth/logout', { refreshToken: rt || undefined });
    this.clearToken();
    return res;
  }

  async logoutAll() {
    return await this.request('POST', '/api/auth/logout-all', {});
  }

  async getSessions() {
    return await this.request('GET', '/api/auth/sessions');
  }

  async revokeSession(sessionId) {
    return await this.request('DELETE', `/api/auth/sessions/${encodeURIComponent(sessionId)}`);
  }

  async getAuditLog() {
    return await this.request('GET', '/api/auth/audit-log');
  }

  async setupTwoFactor() {
    return await this.request('POST', '/api/auth/2fa/setup', {});
  }

  async enableTwoFactor(code) {
    return await this.request('POST', '/api/auth/2fa/enable', { code });
  }

  async disableTwoFactor(payload) {
    return await this.request('POST', '/api/auth/2fa/disable', payload);
  }

  async changePassword(currentPassword, newPassword) {
    return await this.request('POST', '/api/auth/change-password', { currentPassword, newPassword });
  }

  async search(query) {
    return await this.request('GET', `/api/search?q=${encodeURIComponent(query || '')}`);
  }

  async getPostsPaged(page = 1, limit = 10, filters = {}) {
    const params = new URLSearchParams({ page: String(page), limit: String(limit) });
    if (filters.userId) params.set('userId', filters.userId);
    if (filters.category) params.set('category', filters.category);
    if (filters.groupId) params.set('groupId', filters.groupId);
    return await this.request('GET', `/api/posts?${params.toString()}`);
  }

  async uploadFile(file, category = 'post') {
    if (!file) return { ok: false, data: { message: 'No file selected.' } };
    if (!this.isBrowserSupported() || typeof FormData === 'undefined') {
      return null;
    }
    if (!this.discovered) await this.discoverBaseUrl();
    if (this.baseUrl === null) {
      // Offline fallback: read small images as data URL
      if (typeof FileReader !== 'undefined' && /^image\/(png|jpeg|webp|gif)$/i.test(file.type || '')) {
        return await new Promise((resolve) => {
          const reader = new FileReader();
          reader.onload = () => resolve({ ok: true, status: 201, offline: true, data: { success: true, url: reader.result, fileName: file.name, contentType: file.type, sizeBytes: file.size } });
          reader.onerror = () => resolve({ ok: false, data: { message: 'Could not read local file.' } });
          reader.readAsDataURL(file);
        });
      }
      return { ok: false, data: { message: 'Start the live server to upload PDFs and files.' } };
    }

    const fd = new FormData();
    fd.append('file', file);
    fd.append('category', category);

    const headers = { Accept: 'application/json' };
    const token = this.getToken();
    if (token) headers.Authorization = `Bearer ${token}`;

    try {
      const res = await getFetch()(`${this.baseUrl}/api/uploads`, { method: 'POST', headers, body: fd });
      if (!res) return null;
      let data = null;
      try { data = await res.json(); } catch (e) {}
      return { ok: res.ok, status: res.status, data };
    } catch (e) {
      return null;
    }
  }

  async editComment(postId, commentId, text) {
    return await this.request('PUT', `/api/posts/${encodeURIComponent(postId)}/comments/${encodeURIComponent(commentId)}`, { text });
  }

  async deleteComment(postId, commentId) {
    return await this.request('DELETE', `/api/posts/${encodeURIComponent(postId)}/comments/${encodeURIComponent(commentId)}`);
  }

  async sendChatTyping(roomId, isTyping = true) {
    return await this.request('POST', `/api/chat/conversations/${encodeURIComponent(roomId)}/typing`, { isTyping });
  }

  async markChatRead(roomId) {
    return await this.request('POST', `/api/chat/conversations/${encodeURIComponent(roomId)}/read`, {});
  }

  async createReport(payload) {
    return await this.request('POST', '/api/reports', payload);
  }

  async getAdminAnalytics() {
    return await this.request('GET', '/api/admin/analytics');
  }

  async getAdminReports(status = 'pending') {
    return await this.request('GET', `/api/admin/reports?status=${encodeURIComponent(status)}`);
  }

  async resolveAdminReport(id, payload) {
    return await this.request('POST', `/api/admin/reports/${encodeURIComponent(id)}/resolve`, payload);
  }

  async updateUserRole(userId, payload) {
    return await this.request('PATCH', `/api/admin/users/${encodeURIComponent(userId)}/role`, payload);
  }

  async sendEmailVerification() {
    return await this.request('POST', '/api/auth/verify-email/send', {});
  }

  async confirmEmailVerification(code) {
    return await this.request('POST', '/api/auth/verify-email/confirm', { code });
  }

  async forgotPassword(email) {
    return await this.request('POST', '/api/auth/forgot-password', { email });
  }

  async resetPassword(payload) {
    return await this.request('POST', '/api/auth/reset-password', payload);
  }

  async ensureDemoToken(userId) {
    if (!userId) return null;
    const existingToken = this.getToken();
    const existingOwner = this.getTokenUserId();
    if (existingToken && (!existingOwner || String(existingOwner) === String(userId))) {
      return existingToken;
    }
    const res = await this.request('POST', '/api/auth/demo-token', { userId });
    if (res && res.ok && res.data && res.data.token) {
      const resolvedId = (res.data.user && res.data.user.id) ? res.data.user.id : userId;
      this.setToken(res.data.token, resolvedId, res.data.refreshToken || null);
      return res.data.token;
    }
    return null;
  }

  disconnectEvents() {
    if (this._eventSource) {
      try { this._eventSource.close(); } catch (e) {}
      this._eventSource = null;
    }
    this._eventUserId = null;
    this.realtimeConnected = false;
  }

  subscribeEvents(userId = null, onEvent = null, onStatus = null) {
    if (!this.isBrowserSupported() || typeof EventSource === 'undefined') return null;
    if (this.baseUrl === null) return null;

    const targetUser = userId ? String(userId) : '';
    if (this._eventSource && this._eventUserId === targetUser) {
      return this._eventSource;
    }

    this.disconnectEvents();
    this._eventUserId = targetUser;

    const qs = targetUser ? `?userId=${encodeURIComponent(targetUser)}` : '';
    const streamUrl = `${this.baseUrl}/api/events/stream${qs}`;
    let es;
    try {
      es = new EventSource(streamUrl);
    } catch (e) {
      return null;
    }

    this._eventSource = es;

    const handleStatus = (connected) => {
      this.realtimeConnected = connected;
      if (typeof onStatus === 'function') {
        try { onStatus(connected); } catch (e) {}
      }
    };

    es.addEventListener('connected', () => handleStatus(true));
    es.onopen = () => handleStatus(true);
    es.onerror = () => {
      // EventSource automatically reconnects in the browser
      handleStatus(false);
    };

    const eventTypes = [
      'post:created',
      'post:updated',
      'post:deleted',
      'post:reacted',
      'post:shared',
      'comment:created',
      'comment:reacted',
      'comment:deleted',
      'notification:created',
      'chat:message',
      'chat:typing',
      'chat:read',
      'friends:updated',
      'report:created',
      'user:updated'
    ];

    eventTypes.forEach((evtType) => {
      es.addEventListener(evtType, (e) => {
        if (typeof onEvent !== 'function') return;
        let payload = null;
        try {
          payload = e && e.data ? JSON.parse(e.data) : null;
        } catch (err) {
          payload = null;
        }
        try { onEvent(evtType, payload); } catch (err) {}
      });
    });

    return es;
  }
}

export const apiClient = new CampusApiClient();
export default apiClient;
