/**
 * Academic Coursework Showcase — ASP.NET Core REST API Client
 * js/services/apiClient.js
 *
 * Zero-dependency Fetch API client connecting the vanilla ES6 frontend to the
 * ASP.NET Core (.NET 10) backend with automatic base URL discovery, JWT token
 * persistence, and graceful offline fallback for static/Node.js test sandboxes.
 */

export const AUTH_TOKEN_KEY = 'ACADEMIC_SHOWCASE_AUTH_TOKEN';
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

export class CampusApiClient {
  constructor() {
    this.baseUrl = null;
    this.token = safeStorageGet(AUTH_TOKEN_KEY) || null;
    this.discovered = false;
  }

  isBrowserSupported() {
    return typeof window !== 'undefined' && getFetch() !== null;
  }

  getToken() {
    if (!this.token) {
      this.token = safeStorageGet(AUTH_TOKEN_KEY);
    }
    return this.token;
  }

  setToken(token) {
    this.token = token || null;
    safeStorageSet(AUTH_TOKEN_KEY, this.token);
  }

  clearToken() {
    this.token = null;
    safeStorageSet(AUTH_TOKEN_KEY, null);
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
    if (storedUrl) {
      candidates.push(String(storedUrl).replace(/\/+$/, ''));
    }

    // Same-origin relative path (works seamlessly when hosted by ASP.NET Core Kestrel)
    if (typeof window !== 'undefined' && window.location && /^https?:/i.test(window.location.protocol)) {
      candidates.push('');
    }

    // Fallback when frontend is served from a separate static server port while .NET runs on :5000
    candidates.push('http://localhost:5000');

    const uniqueCandidates = [];
    candidates.forEach((c) => {
      if (!uniqueCandidates.includes(c)) uniqueCandidates.push(c);
    });

    for (const candidate of uniqueCandidates) {
      try {
        const res = await fetchFn(`${candidate}/api/health`, {
          method: 'GET',
          headers: { Accept: 'application/json' }
        });
        if (res && res.ok) {
          const data = await res.json();
          if (data && data.status === 'healthy') {
            this.baseUrl = candidate;
            this.discovered = true;
            return candidate;
          }
        }
      } catch (e) {
        // Candidate unreachable; try next
      }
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
      const res = await getFetch()(`${base}/api/health`, {
        method: 'GET',
        headers: { Accept: 'application/json' }
      });
      if (!res || !res.ok) return null;
      return await res.json();
    } catch (e) {
      return null;
    }
  }

  async request(method, path, body = undefined, currentUserId = null) {
    if (!this.isBrowserSupported()) return null;
    if (!this.discovered) {
      await this.discoverBaseUrl();
    }
    if (this.baseUrl === null) return null;

    const headers = {
      Accept: 'application/json'
    };

    const token = this.getToken();
    if (token) {
      headers.Authorization = `Bearer ${token}`;
    }
    if (currentUserId) {
      headers['X-Campus-User-Id'] = String(currentUserId);
    }

    const fetchOptions = {
      method,
      headers
    };

    if (body !== undefined && method !== 'GET' && method !== 'HEAD') {
      headers['Content-Type'] = 'application/json';
      fetchOptions.body = JSON.stringify(body);
    }

    try {
      const res = await getFetch()(`${this.baseUrl}${path}`, fetchOptions);
      if (!res) return null;

      let data = null;
      try {
        data = await res.json();
      } catch (e) {
        data = null;
      }

      if (!res.ok) {
        return { ok: false, status: res.status, data };
      }

      return { ok: true, status: res.status, data };
    } catch (e) {
      return null;
    }
  }

  async bootstrap(currentUserId = null) {
    const res = await this.request('GET', '/api/bootstrap', undefined, currentUserId);
    return res && res.ok ? res.data : null;
  }

  async login(identifier, password) {
    return await this.request('POST', '/api/auth/login', { identifier, password });
  }

  async register(userData) {
    return await this.request('POST', '/api/auth/register', userData);
  }

  async ensureDemoToken(userId) {
    if (!userId || this.getToken()) return this.getToken();
    const res = await this.request('POST', '/api/auth/demo-token', { userId });
    if (res && res.ok && res.data && res.data.token) {
      this.setToken(res.data.token);
      return res.data.token;
    }
    return null;
  }
}

export const apiClient = new CampusApiClient();
export default apiClient;
