/**
 * Academic Coursework Showcase — Reactive State Store & Domain Services
 * js/store/state.js
 *
 * Backed by LocalStorage ('ACADEMIC_SHOWCASE_STATE_V1') with automatic seed hydration,
 * PubSub event bus, and clean domain service methods ready to connect to a future
 * ASP.NET Core REST API backend.
 */

import {
  initialUsers,
  initialPosts,
  initialComments,
  initialFriendRequests,
  initialConversations,
  initialMessages,
  initialGroups,
  initialMarketplace,
  initialAdCampaigns,
  initialOrders,
  initialNotifications,
  initialOpportunities
} from './mockData.js';
import { apiClient } from '../services/apiClient.js';

export const STORAGE_KEY = 'ACADEMIC_SHOWCASE_STATE_V1';

// In-memory fallback for environments without localStorage (e.g. Node.js tests)
let memoryStorage = {};

const getStorageItem = (key) => {
  try {
    if (typeof window !== 'undefined' && window.localStorage) {
      return window.localStorage.getItem(key);
    }
    return memoryStorage[key] || null;
  } catch (e) {
    return memoryStorage[key] || null;
  }
};

const setStorageItem = (key, value) => {
  if (typeof window !== 'undefined' && window.localStorage) {
    window.localStorage.setItem(key, value);
  } else {
    memoryStorage[key] = value;
  }
};

export class StateManager {
  constructor() {
    this.subscribers = new Map();
    this.data = this.loadState();
    this.backendConnected = false;
    this.backendInfo = null;
    this.realtimeConnected = false;
    this._syncInFlight = null;
    this._syncQueue = Promise.resolve();
    this._broadcastChannel = null;

    if (typeof BroadcastChannel !== 'undefined') {
      try {
        this._broadcastChannel = new BroadcastChannel('campusconnect_realtime_v1');
        this._broadcastChannel.onmessage = (e) => {
          if (e && e.data && e.data.type) {
            this.applyRealtimeEvent(e.data.type, e.data.payload, true);
          }
        };
      } catch (e) {}
    }

    if (apiClient && typeof apiClient.isBrowserSupported === 'function' && apiClient.isBrowserSupported()) {
      this.syncFromBackend();
    }
  }

  _broadcastLocal(type, payload) {
    if (this._broadcastChannel) {
      try {
        this._broadcastChannel.postMessage({ type, payload });
      } catch (e) {}
    }
  }

  connectRealtime() {
    if (!this.backendConnected || !apiClient || typeof apiClient.subscribeEvents !== 'function') return;
    const userId = this.data ? this.data.currentUserId : null;
    apiClient.subscribeEvents(
      userId,
      (eventType, payload) => this.applyRealtimeEvent(eventType, payload, false),
      (connected) => {
        this.realtimeConnected = connected;
        this.publish('realtime:status', { connected });
        this.publish('backend:status', {
          connected: this.backendConnected,
          realtime: connected,
          info: this.backendInfo
        });
      }
    );
  }

  applyRealtimeEvent(eventType, payload, fromLocalTab = false) {
    if (!payload && eventType !== 'friends:updated') return;

    switch (eventType) {
      case 'comment:created': {
        const postId = payload.postId || (payload.comment && payload.comment.postId);
        const comment = payload.comment;
        if (!postId || !comment || !comment.id) return;

        if (!Array.isArray(this.data.comments)) this.data.comments = [];
        const exists = this.data.comments.some((c) => c.id === comment.id);
        if (!exists) {
          this.data.comments.push(comment);
        }

        const post = this.data.posts.find((p) => p.id === postId);
        if (post) {
          if (!Array.isArray(post.comments)) post.comments = [];
          if (!post.comments.some((c) => c.id === comment.id)) {
            post.comments.push(comment);
          }
          post.commentsCount = typeof payload.commentsCount === 'number'
            ? payload.commentsCount
            : post.comments.length;
        }

        this.saveState();
        this.publish('comment:added', { postId, comment, commentsCount: post ? post.commentsCount : undefined, isRemote: true, fromLocalTab });
        this.publish('comments:updated', { postId });
        break;
      }

      case 'comment:deleted': {
        const postId = payload.postId;
        const removedIds = Array.isArray(payload.removedIds)
          ? payload.removedIds
          : (payload.commentId ? [payload.commentId] : []);
        if (!postId || removedIds.length === 0) return;

        const removedSet = new Set(removedIds);
        if (Array.isArray(this.data.comments)) {
          this.data.comments = this.data.comments.filter((c) => !(c.postId === postId && removedSet.has(c.id)));
        }
        const post = this.data.posts.find((p) => p.id === postId);
        if (post) {
          if (Array.isArray(post.comments)) {
            post.comments = post.comments.filter((c) => !removedSet.has(c.id));
          }
          post.commentsCount = typeof payload.commentsCount === 'number'
            ? payload.commentsCount
            : (Array.isArray(post.comments) ? post.comments.length : 0);
        }

        this.saveState();
        this.publish('comment:removed', { postId, removedIds, commentsCount: post ? post.commentsCount : 0, isRemote: true });
        this.publish('comments:updated', { postId });
        break;
      }

      case 'comment:reacted': {
        const { postId, commentId, reactions } = payload;
        if (!postId || !commentId || !reactions) return;
        const c = (this.data.comments || []).find((x) => x.id === commentId && x.postId === postId);
        if (c) c.reactions = reactions;
        const post = this.data.posts.find((p) => p.id === postId);
        const embedded = post && Array.isArray(post.comments)
          ? post.comments.find((x) => x.id === commentId)
          : null;
        if (embedded) embedded.reactions = reactions;
        this.saveState();
        this.publish('comment:updated', { postId, commentId, reactions });
        break;
      }

      case 'comment:updated': {
        const { postId, commentId, text, updatedAt, reactions } = payload;
        if (!postId || !commentId) return;
        const c = (this.data.comments || []).find((x) => x.id === commentId && x.postId === postId);
        if (c) {
          if (text !== undefined) c.text = text;
          if (updatedAt !== undefined) c.updatedAt = updatedAt;
          if (reactions !== undefined) c.reactions = reactions;
        }
        const post = this.data.posts.find((p) => p.id === postId);
        const embedded = post && Array.isArray(post.comments)
          ? post.comments.find((x) => x.id === commentId)
          : null;
        if (embedded) {
          if (text !== undefined) embedded.text = text;
          if (updatedAt !== undefined) embedded.updatedAt = updatedAt;
          if (reactions !== undefined) embedded.reactions = reactions;
        }
        this.saveState();
        this.publish('comment:updated', { postId, commentId, text, updatedAt, reactions });
        break;
      }

      case 'chat:typing': {
        this.publish('chat:typing', payload);
        break;
      }

      case 'chat:read': {
        const { roomId, readerId } = payload;
        if (roomId && readerId && Array.isArray(this.data.messages)) {
          this.data.messages.forEach((m) => {
            if (m.conversationId === roomId) {
              if (!Array.isArray(m.readBy)) m.readBy = [m.senderId];
              if (!m.readBy.includes(readerId)) m.readBy.push(readerId);
            }
          });
          this.saveState();
        }
        this.publish('chat:read', payload);
        break;
      }

      case 'user:updated': {
        if (!payload || !payload.id) return;
        const idx = this.data.users.findIndex((u) => u.id === payload.id);
        if (idx > -1) {
          this.data.users[idx] = { ...this.data.users[idx], ...payload };
          this.saveState();
          this.publish('user:updated', this.data.users[idx]);
          if (this.data.currentUserId === payload.id) {
            this.publish('auth:changed', this.data.users[idx]);
          }
        }
        break;
      }

      case 'report:created': {
        this.publish('report:created', payload);
        break;
      }

      case 'post:created': {
        if (!payload.id) return;
        if (this.data.posts.some((p) => p.id === payload.id)) return;
        this.data.posts.unshift(payload);
        this.saveState();
        this.publish('posts:created', payload);
        this.publish('state:posts', this.data.posts);
        break;
      }

      case 'post:updated': {
        if (!payload.id) return;
        const idx = this.data.posts.findIndex((p) => p.id === payload.id);
        if (idx > -1) {
          this.data.posts[idx] = { ...this.data.posts[idx], ...payload };
          this.saveState();
          this.publish('post:updated', this.data.posts[idx]);
          this.publish('posts:updated', this.data.posts);
        }
        break;
      }

      case 'post:deleted': {
        const postId = payload.postId;
        if (!postId) return;
        const prevLen = this.data.posts.length;
        this.data.posts = this.data.posts.filter((p) => p.id !== postId);
        if (Array.isArray(this.data.comments)) {
          this.data.comments = this.data.comments.filter((c) => c.postId !== postId);
        }
        if (this.data.posts.length !== prevLen) {
          this.saveState();
          this.publish('posts:deleted', { postId });
          this.publish('state:posts', this.data.posts);
        }
        break;
      }

      case 'post:reacted': {
        const { postId, reactions } = payload;
        if (!postId || !reactions) return;
        const post = this.data.posts.find((p) => p.id === postId);
        if (!post) return;
        post.reactions = reactions;
        this.saveState();
        this.publish('reaction:toggled', { postId, reactions, isRemote: true });
        break;
      }

      case 'post:shared': {
        const { postId, sharesCount, newPost } = payload;
        const orig = this.data.posts.find((p) => p.id === postId);
        if (orig && typeof sharesCount === 'number') {
          orig.sharesCount = sharesCount;
        }
        let addedNew = false;
        if (newPost && newPost.id && !this.data.posts.some((p) => p.id === newPost.id)) {
          this.data.posts.unshift(newPost);
          addedNew = true;
        }
        this.saveState();
        this.publish('posts:shared', { postId, sharesCount, newPost: addedNew ? newPost : null, isRemote: true });
        break;
      }

      case 'notification:created': {
        if (!payload.id) return;
        if (!Array.isArray(this.data.notifications)) this.data.notifications = [];
        if (this.data.notifications.some((n) => n.id === payload.id)) return;
        this.data.notifications.unshift(payload);
        this.saveState();
        this.publish('notifications:updated', this.getNotifications());
        this.publish('notification:new', payload);
        break;
      }

      case 'chat:message': {
        const { roomId, message, lastMessageSnippet, lastMessageTimestamp } = payload;
        if (!roomId || !message || !message.id) return;
        if (!Array.isArray(this.data.messages)) this.data.messages = [];
        const exists = this.data.messages.some((m) => m.id === message.id);
        if (!exists) {
          this.data.messages.push(message);
        }
        const conv = (this.data.conversations || []).find((c) => c.id === roomId);
        if (conv) {
          conv.lastMessage = message.text;
          conv.lastMessageSnippet = lastMessageSnippet || String(message.text || '').slice(0, 140);
          conv.lastMessageTimestamp = lastMessageTimestamp || message.timestamp;
          if (!exists && message.senderId !== this.data.currentUserId) {
            conv.unreadCount = (conv.unreadCount || 0) + 1;
          }
        }
        this.saveState();
        this.publish('messages:sent', message);
        this.publish('conversations:updated', this.getConversations());
        break;
      }

      case 'friends:updated': {
        if (this.backendConnected && apiClient && apiClient.isBrowserSupported()) {
          const uid = this.data.currentUserId;
          Promise.all([
            apiClient.request('GET', `/api/friends?userId=${encodeURIComponent(uid || '')}`, undefined, uid),
            apiClient.request('GET', `/api/friends/requests?userId=${encodeURIComponent(uid || '')}`, undefined, uid)
          ]).then(([friendsRes, reqRes]) => {
            const current = this.getCurrentUser();
            if (current && friendsRes && friendsRes.ok && Array.isArray(friendsRes.data)) {
              current.friends = friendsRes.data.map((f) => f.id);
            }
            if (reqRes && reqRes.ok && reqRes.data) {
              const incoming = Array.isArray(reqRes.data.incoming) ? reqRes.data.incoming : [];
              const outgoing = Array.isArray(reqRes.data.outgoing) ? reqRes.data.outgoing : [];
              this.data.friendRequests = [...incoming, ...outgoing];
            }
            this.saveState();
            this.publish('friends:updated', this.getFriends());
            this.publish('friendRequests:updated', this.getFriendRequests());
          }).catch(() => {});
        }
        break;
      }
    }
  }

  _syncApi(method, path, body) {
    if (!this.backendConnected || !apiClient || !apiClient.isBrowserSupported()) return;
    const currentUserId = this.data ? this.data.currentUserId : null;
    try {
      this._syncQueue = this._syncQueue
        .then(() => apiClient.request(method, path, body, currentUserId))
        .catch(() => {});
    } catch (e) {}
  }

  async syncFromBackend() {
    if (!apiClient || typeof apiClient.isBrowserSupported !== 'function' || !apiClient.isBrowserSupported()) {
      return false;
    }
    if (this._syncInFlight) return this._syncInFlight;

    this._syncInFlight = (async () => {
      try {
        const health = await apiClient.checkHealth();
        if (!health || health.status !== 'healthy') {
          this.backendConnected = false;
          this.backendInfo = null;
          this.publish('backend:status', { connected: false, info: null });
          return false;
        }

        this.backendConnected = true;
        this.backendInfo = health;
        this.publish('backend:status', { connected: true, info: health });

        const snapshot = await apiClient.bootstrap(this.data.currentUserId);
        if (!snapshot || !Array.isArray(snapshot.users)) {
          return false;
        }

        const prevUserId = this.data.currentUserId;
        let nextUserId = prevUserId;
        if (nextUserId && !snapshot.users.some((u) => u.id === nextUserId)) {
          nextUserId = snapshot.users[0] ? snapshot.users[0].id : null;
        }

        this.data = {
          ...this.data,
          currentUserId: nextUserId,
          users: snapshot.users,
          posts: Array.isArray(snapshot.posts) ? snapshot.posts : this.data.posts,
          comments: Array.isArray(snapshot.comments) ? snapshot.comments : this.data.comments,
          friendRequests: Array.isArray(snapshot.friendRequests) ? snapshot.friendRequests : this.data.friendRequests,
          conversations: Array.isArray(snapshot.conversations) ? snapshot.conversations : this.data.conversations,
          messages: Array.isArray(snapshot.messages) ? snapshot.messages : this.data.messages,
          groups: Array.isArray(snapshot.groups) ? snapshot.groups : this.data.groups,
          marketplace: Array.isArray(snapshot.marketplace) ? snapshot.marketplace : this.data.marketplace,
          adCampaigns: Array.isArray(snapshot.adCampaigns) ? snapshot.adCampaigns : this.data.adCampaigns,
          orders: Array.isArray(snapshot.orders) ? snapshot.orders : this.data.orders,
          notifications: Array.isArray(snapshot.notifications) ? snapshot.notifications : (this.data.notifications || []),
          opportunities: Array.isArray(snapshot.opportunities) ? snapshot.opportunities : (this.data.opportunities || []),
          lastUpdated: snapshot.lastUpdated || new Date().toISOString()
        };

        this.saveState();

        if (nextUserId) {
          await apiClient.ensureDemoToken(nextUserId);
        }

        this.connectRealtime();

        this.publish('backend:synced', snapshot);
        this.publish('posts:created', null);
        this.publish('groups:updated', this.data.groups);
        this.publish('marketplace:updated', this.data.marketplace);
        this.publish('ads:updated', this.data.adCampaigns);
        this.publish('orders:updated', this.data.orders);
        this.publish('notifications:updated', this.getNotifications());
        this.publish('opportunities:updated', this.getOpportunities());
        this.publish('friendRequests:updated', this.getFriendRequests());
        this.publish('conversations:updated', this.getConversations());
        this.publish('user:updated', this.getCurrentUser());
        return true;
      } catch (e) {
        return false;
      } finally {
        this._syncInFlight = null;
      }
    })();

    return this._syncInFlight;
  }

  // ==========================================================================
  // Persistence & Hydration
  // ==========================================================================

  getDefaultState() {
    return {
      currentUserId: 'u1', // Default to Harry Thorne for immediate rich preview
      users: Array.isArray(initialUsers) ? [...initialUsers] : [],
      posts: Array.isArray(initialPosts) ? [...initialPosts] : [],
      comments: Array.isArray(initialComments) ? [...initialComments] : [],
      friendRequests: Array.isArray(initialFriendRequests) ? [...initialFriendRequests] : [],
      conversations: Array.isArray(initialConversations) ? [...initialConversations] : [],
      messages: Array.isArray(initialMessages) ? [...initialMessages] : [],
      groups: Array.isArray(initialGroups) ? [...initialGroups] : [],
      marketplace: Array.isArray(initialMarketplace) ? [...initialMarketplace] : [],
      adCampaigns: Array.isArray(initialAdCampaigns) ? [...initialAdCampaigns] : [],
      orders: Array.isArray(initialOrders) ? [...initialOrders] : [],
      notifications: Array.isArray(initialNotifications) ? [...initialNotifications] : [],
      opportunities: Array.isArray(initialOpportunities) ? [...initialOpportunities] : [],
      lastUpdated: new Date().toISOString()
    };
  }

  loadState() {
    const defaultState = this.getDefaultState();
    let raw = null;
    try {
      raw = getStorageItem(STORAGE_KEY);
    } catch (e) {
      this.saveState(defaultState);
      return defaultState;
    }

    if (!raw) {
      this.saveState(defaultState);
      return defaultState;
    }

    try {
      const parsed = JSON.parse(raw);
      if (!parsed || typeof parsed !== 'object' || Array.isArray(parsed)) {
        this.saveState(defaultState);
        return defaultState;
      }

      return {
        ...defaultState,
        ...parsed,
        users: Array.isArray(parsed.users) ? parsed.users : defaultState.users,
        posts: Array.isArray(parsed.posts) ? parsed.posts : defaultState.posts,
        comments: Array.isArray(parsed.comments) ? parsed.comments : defaultState.comments,
        friendRequests: Array.isArray(parsed.friendRequests) ? parsed.friendRequests : defaultState.friendRequests,
        conversations: Array.isArray(parsed.conversations) ? parsed.conversations : defaultState.conversations,
        messages: Array.isArray(parsed.messages) ? parsed.messages : defaultState.messages,
        groups: Array.isArray(parsed.groups) ? parsed.groups : defaultState.groups,
        marketplace: Array.isArray(parsed.marketplace) ? parsed.marketplace : defaultState.marketplace,
        adCampaigns: Array.isArray(parsed.adCampaigns) ? parsed.adCampaigns : defaultState.adCampaigns,
        orders: Array.isArray(parsed.orders) ? parsed.orders : defaultState.orders,
        notifications: Array.isArray(parsed.notifications) ? parsed.notifications : defaultState.notifications,
        opportunities: Array.isArray(parsed.opportunities) ? parsed.opportunities : defaultState.opportunities
      };
    } catch (e) {
      this.saveState(defaultState);
      return defaultState;
    }
  }

  init() {
    this.data = this.loadState();
    return this.data;
  }

  save() {
    return this.saveState();
  }

  saveState(nextData = this.data) {
    this.data = {
      ...nextData,
      lastUpdated: new Date().toISOString()
    };
    try {
      setStorageItem(STORAGE_KEY, JSON.stringify(this.data));
    } catch (e) {
      // Safely catch QuotaExceededError or write failures without unhandled exception
    }
  }

  resetToSeedData() {
    const defaultState = this.getDefaultState();
    this.saveState(defaultState);
    this._syncApi('POST', '/api/system/reset');
    this.publish('state:reset', this.data);
    return this.data;
  }

  // ==========================================================================
  // PubSub Event Bus
  // ==========================================================================

  subscribe(event, callback) {
    if (typeof callback !== 'function') {
      throw new TypeError('Subscriber callback must be a function');
    }
    if (!this.subscribers.has(event)) {
      this.subscribers.set(event, new Set());
    }
    this.subscribers.get(event).add(callback);

    // Return unsubscribe function
    return () => {
      const subs = this.subscribers.get(event);
      if (subs) {
        subs.delete(callback);
        if (subs.size === 0) {
          this.subscribers.delete(event);
        }
      }
    };
  }

  publish(event, data) {
    const subs = this.subscribers.get(event);
    if (subs) {
      subs.forEach((cb) => {
        try {
          cb(data);
        } catch (err) {
          console.error(`Error in event listener for "${event}":`, err);
        }
      });
    }
    // Also dispatch a wildcard event listener if registered
    const allSubs = this.subscribers.get('*');
    if (allSubs) {
      allSubs.forEach((cb) => {
        try {
          cb({ event, data });
        } catch (err) {
          console.error(`Error in wildcard listener for "${event}":`, err);
        }
      });
    }
  }

  // ==========================================================================
  // User & Authentication Services
  // ==========================================================================

  getCurrentUser() {
    if (!this.data.currentUserId) return null;
    return this.data.users.find((u) => u.id === this.data.currentUserId) || null;
  }

  setCurrentUser(userOrId) {
    const userId = typeof userOrId === 'object' && userOrId !== null ? userOrId.id : userOrId;
    const nextId = userId || null;
    this.data.currentUserId = nextId;
    if (apiClient && typeof apiClient.getTokenUserId === 'function') {
      const tokenOwner = apiClient.getTokenUserId();
      if (tokenOwner && nextId && String(tokenOwner) !== String(nextId)) {
        apiClient.clearToken();
      } else if (!nextId) {
        apiClient.clearToken();
      }
    }
    this.saveState();
    if (this.backendConnected && nextId && apiClient && typeof apiClient.ensureDemoToken === 'function') {
      const p = apiClient.ensureDemoToken(nextId);
      if (p && typeof p.catch === 'function') p.catch(() => {});
    }
    this.connectRealtime();
    this.publish('auth:changed', this.getCurrentUser());
  }

  getUserById(id) {
    return this.data.users.find((u) => u.id === id) || null;
  }

  onAuthChange(callback) {
    return this.subscribe('auth:changed', callback);
  }

  login(emailOrStudentId, password) {
    if (!emailOrStudentId || !password) {
      return { success: false, message: 'Email or Student ID and password are required.' };
    }
    const cleanId = emailOrStudentId.trim().toLowerCase();
    const user = this.data.users.find((u) =>
      (u.email && u.email.toLowerCase() === cleanId) ||
      (u.studentId && u.studentId.toLowerCase() === cleanId)
    );

    if (!user) {
      return { success: false, message: 'Invalid email/student ID or password.' };
    }
    if (user.password && user.password !== password) {
      return { success: false, message: 'Invalid email/student ID or password.' };
    }

    this.data.currentUserId = user.id;
    if (apiClient && typeof apiClient.getTokenUserId === 'function') {
      const tokenOwner = apiClient.getTokenUserId();
      if (tokenOwner && String(tokenOwner) !== String(user.id)) {
        apiClient.clearToken();
      }
    }
    this.saveState();
    if (this.backendConnected && apiClient && typeof apiClient.ensureDemoToken === 'function') {
      const p = apiClient.ensureDemoToken(user.id);
      if (p && typeof p.catch === 'function') p.catch(() => {});
    }
    this.publish('auth:login', user);
    this.publish('auth:changed', user);
    const token = `jwt_mock_${user.id}_${Date.now()}`;
    return { success: true, message: 'Login successful.', user, token };
  }

  register(userData) {
    if (!userData.email || !userData.name || !userData.password) {
      return { success: false, message: 'Name, email, and password are required.' };
    }
    const cleanEmail = userData.email.trim().toLowerCase();
    const existing = this.data.users.find((u) => u.email.toLowerCase() === cleanEmail);
    if (existing) {
      return { success: false, message: 'An account with this email already exists.' };
    }

    const departmentMap = {
      'Computer Science': 'School of Computing',
      'Artificial Intelligence': 'Data Science Institute',
      'Software Engineering': 'School of Computing',
      'Cybersecurity': 'School of Computing',
      'Bioinformatics': 'Faculty of Sciences'
    };

    const major = userData.major || 'Computer Science';
    const department = userData.department || departmentMap[major] || 'School of Computing';

    const newUser = {
      id: 'u_' + Date.now().toString(36) + '_' + Math.random().toString(36).slice(2, 6),
      name: userData.name.trim(),
      email: cleanEmail,
      password: userData.password,
      headline: userData.headline || `${major} Scholar`,
      major: major,
      department: department,
      semester: userData.semester || 'Fall 2026',
      university: userData.university || 'Punjab University',
      year: userData.year || 'Freshman',
      bio: userData.bio || 'Student scholar showcasing coursework, projects, and research.',
      avatar: userData.avatar || 'assets/images/avatar-1.svg',
      coverImage: userData.coverImage || 'assets/images/cover-default.svg',
      studentId: userData.studentId || `PU-${new Date().getFullYear()}-${Math.floor(1000 + Math.random() * 9000)}`,
      gpa: userData.gpa || '3.50',
      location: userData.location || 'Campus Science Center',
      skills: userData.skills || [],
      courses: userData.courses || [],
      friends: [],
      createdAt: new Date().toISOString()
    };

    this.data.users.push(newUser);
    this.data.currentUserId = newUser.id;
    if (apiClient && typeof apiClient.clearToken === 'function') {
      apiClient.clearToken();
    }
    this.saveState();
    this.publish('users:created', newUser);
    this.publish('auth:login', newUser);
    this.publish('auth:changed', newUser);
    const token = `jwt_mock_${newUser.id}_${Date.now()}`;
    return { success: true, message: 'Account registered successfully.', user: newUser, token };
  }

  async loginAsync(emailOrStudentId, password, twoFactorCode = null) {
    if (!emailOrStudentId || !password) {
      return { success: false, message: 'Email or Student ID and password are required.' };
    }

    if (apiClient && apiClient.isBrowserSupported()) {
      const health = this.backendConnected ? this.backendInfo : await apiClient.checkHealth();
      if (health && health.status === 'healthy') {
        this.backendConnected = true;
        this.backendInfo = health;
        const res = await apiClient.login(emailOrStudentId.trim(), password, twoFactorCode);
        if (res && res.status === 202 && res.data && res.data.requiresTwoFactor) {
          return res.data;
        }
        if (res && res.ok && res.data && res.data.success && res.data.user) {
          if (res.data.token) apiClient.setToken(res.data.token, res.data.user.id, res.data.refreshToken || null);
          const idx = this.data.users.findIndex((u) => u.id === res.data.user.id);
          if (idx > -1) {
            this.data.users[idx] = { ...this.data.users[idx], ...res.data.user };
          } else {
            this.data.users.push(res.data.user);
          }
          this.data.currentUserId = res.data.user.id;
          this.saveState();
          this.publish('backend:status', { connected: true, info: health });
          this.publish('auth:login', res.data.user);
          this.publish('auth:changed', res.data.user);
          return res.data;
        }
        if (res && (res.status === 401 || res.status === 423 || res.status === 429)) {
          return (res.data && res.data.message)
            ? res.data
            : { success: false, message: 'Invalid email/student ID or password.' };
        }
      }
    }

    return this.login(emailOrStudentId, password);
  }

  async registerAsync(userData) {
    if (!userData || !userData.email || !userData.name || !userData.password) {
      return { success: false, message: 'Name, email, and password are required.' };
    }

    if (apiClient && apiClient.isBrowserSupported()) {
      const health = this.backendConnected ? this.backendInfo : await apiClient.checkHealth();
      if (health && health.status === 'healthy') {
        this.backendConnected = true;
        this.backendInfo = health;
        const res = await apiClient.register(userData);
        if (res && res.ok && res.data && res.data.success && res.data.user) {
          if (res.data.token) apiClient.setToken(res.data.token, res.data.user.id, res.data.refreshToken || null);
          const idx = this.data.users.findIndex((u) => u.id === res.data.user.id);
          if (idx > -1) {
            this.data.users[idx] = { ...this.data.users[idx], ...res.data.user };
          } else {
            this.data.users.push(res.data.user);
          }
          this.data.currentUserId = res.data.user.id;
          this.saveState();
          this.publish('backend:status', { connected: true, info: health });
          this.publish('users:created', res.data.user);
          this.publish('auth:login', res.data.user);
          this.publish('auth:changed', res.data.user);
          return res.data;
        }
        if (res && (res.status === 400 || res.status === 409)) {
          return (res.data && res.data.message)
            ? res.data
            : { success: false, message: 'An account with this email already exists.' };
        }
      }
    }

    return this.register(userData);
  }

  logout() {
    if (this.backendConnected && apiClient && typeof apiClient.logoutServer === 'function') {
      const p = apiClient.logoutServer();
      if (p && typeof p.catch === 'function') p.catch(() => {});
    } else if (apiClient && typeof apiClient.clearToken === 'function') {
      apiClient.clearToken();
    }
    if (apiClient && typeof apiClient.disconnectEvents === 'function') {
      apiClient.disconnectEvents();
    }
    this.realtimeConnected = false;
    this.data.currentUserId = null;
    this.saveState();
    this.publish('auth:logout', null);
    this.publish('auth:changed', null);
  }

  updateProfile(userId, updates) {
    const index = this.data.users.findIndex((u) => u.id === userId);
    if (index === -1) return null;

    this.data.users[index] = {
      ...this.data.users[index],
      ...updates,
      id: userId // Ensure ID is immutable
    };
    this.saveState();
    this._syncApi('PUT', `/api/users/${encodeURIComponent(userId)}`, updates);
    this.publish('user:updated', this.data.users[index]);
    if (this.data.currentUserId === userId) {
      this.publish('auth:changed', this.data.users[index]);
    }
    return this.data.users[index];
  }

  // ==========================================================================
  // Post & Feed Services
  // ==========================================================================

  getPosts(filter = {}) {
    let list = [...this.data.posts];

    if (filter.userId) {
      list = list.filter((p) => p.authorId === filter.userId);
    }
    if (filter.category) {
      const cat = filter.category.toLowerCase();
      list = list.filter((p) => {
        if (p.courseCode && p.courseCode.toLowerCase().includes(cat)) return true;
        return p.tags && p.tags.some((t) => t.toLowerCase().includes(cat));
      });
    }
    if (filter.groupId) {
      list = list.filter((p) => p.groupId === filter.groupId);
    }

    return list.sort((a, b) => new Date(b.createdAt) - new Date(a.createdAt));
  }

  getPostById(postId) {
    return this.data.posts.find((p) => p.id === postId) || null;
  }

  createPost(postData = {}) {
    const currentUser = this.getCurrentUser();
    const newPost = {
      id: 'p_' + Date.now().toString(36) + '_' + Math.random().toString(36).substring(2, 7),
      authorId: postData.authorId || (currentUser ? currentUser.id : 'u1'),
      title: postData.title ? postData.title.trim() : 'Coursework Update',
      courseCode: postData.courseCode ? postData.courseCode.trim() : 'CS501',
      tags: Array.isArray(postData.tags) ? postData.tags : ['#Coursework', '#Academic'],
      content: postData.content ? postData.content.trim() : '',
      media: postData.media || '',
      codeSnippet: postData.codeSnippet || null,
      reactions: {
        like: [],
        heart: [],
        celebrate: [],
        idea: [],
        thinking: []
      },
      commentsCount: 0,
      sharesCount: typeof postData.sharesCount === 'number' ? postData.sharesCount : 0,
      groupId: postData.groupId || null,
      originalPostId: postData.originalPostId || null,
      originalPost: postData.originalPost || null,
      comments: [],
      createdAt: new Date().toISOString()
    };

    this.data.posts.unshift(newPost);
    this.saveState();
    this._syncApi('POST', '/api/posts', newPost);
    this._broadcastLocal('post:created', newPost);
    this.publish('posts:created', newPost);
    this.publish('state:posts', this.data.posts);
    this.publish('posts:updated', this.data.posts);
    return newPost;
  }

  deletePost(postId) {
    const idx = this.data.posts.findIndex((p) => p.id === postId);
    if (idx === -1) return false;

    this.data.posts.splice(idx, 1);
    if (Array.isArray(this.data.comments)) {
      this.data.comments = this.data.comments.filter((c) => c.postId !== postId);
    }

    this.saveState();
    this._syncApi('DELETE', `/api/posts/${encodeURIComponent(postId)}`);
    this.publish('posts:deleted', { postId });
    this.publish('state:posts', this.data.posts);
    this.publish('posts:updated', this.data.posts);
    return true;
  }

  toggleReaction(postId, reactionType = 'like') {
    const ALLOWED_REACTIONS = ['like', 'heart', 'celebrate', 'idea', 'thinking'];
    if (!ALLOWED_REACTIONS.includes(reactionType)) {
      reactionType = 'like';
    }

    const post = this.data.posts.find((p) => p.id === postId);
    if (!post) throw new Error(`Post with id "${postId}" not found`);

    const currentUser = this.getCurrentUser();
    const currentUserId = currentUser ? currentUser.id : 'u1';

    if (!post.reactions) {
      post.reactions = { like: [], heart: [], celebrate: [], idea: [], thinking: [] };
    }
    if (!post.reactions[reactionType]) {
      post.reactions[reactionType] = [];
    }

    const typeList = post.reactions[reactionType];
    const index = typeList.indexOf(currentUserId);

    if (index > -1) {
      typeList.splice(index, 1);
    } else {
      Object.keys(post.reactions).forEach((type) => {
        const idx = post.reactions[type].indexOf(currentUserId);
        if (idx > -1) post.reactions[type].splice(idx, 1);
      });
      typeList.push(currentUserId);
    }

    this.saveState();
    this._syncApi('POST', `/api/posts/${encodeURIComponent(postId)}/reactions`, { reactionType, userId: currentUserId });
    this._broadcastLocal('post:reacted', { postId, reactions: post.reactions });
    this.publish('reaction:toggled', { postId, reactionType, reactions: post.reactions });
    this.publish('state:posts', this.data.posts);
    this.publish('posts:updated', this.data.posts);
    return post;
  }

  addComment(postId, text, parentCommentId = null) {
    if (!text || typeof text !== 'string' || !text.trim()) {
      throw new Error('Comment text cannot be empty');
    }

    const post = this.data.posts.find((p) => p.id === postId);
    if (!post) throw new Error(`Post with id "${postId}" not found`);

    const currentUser = this.getCurrentUser();
    const newComment = {
      id: 'c_' + Date.now().toString(36) + '_' + Math.random().toString(36).substring(2, 7),
      postId,
      authorId: currentUser ? currentUser.id : 'u1',
      text: text.trim(),
      parentCommentId: parentCommentId || null,
      parentId: parentCommentId || null,
      reactions: { like: [] },
      createdAt: new Date().toISOString()
    };

    if (!Array.isArray(post.comments)) {
      post.comments = [];
    }
    post.comments.push(newComment);

    if (!Array.isArray(this.data.comments)) {
      this.data.comments = [];
    }
    this.data.comments.push(newComment);

    post.commentsCount = (post.commentsCount || 0) + 1;

    this.saveState();
    this._syncApi('POST', `/api/posts/${encodeURIComponent(postId)}/comments`, {
      id: newComment.id,
      authorId: newComment.authorId,
      text: newComment.text,
      parentCommentId: newComment.parentCommentId,
      parentId: newComment.parentId
    });
    this._broadcastLocal('comment:created', { postId, comment: newComment, commentsCount: post.commentsCount });
    this.publish('comments:created', newComment);
    this.publish('state:posts', this.data.posts);
    this.publish('posts:updated', this.data.posts);
    return newComment;
  }

  editComment(postId, commentId, newText) {
    if (!newText || typeof newText !== 'string' || !newText.trim()) {
      throw new Error('Comment text cannot be empty');
    }
    const clean = newText.trim();
    const now = new Date().toISOString();
    const c = (this.data.comments || []).find((x) => x.id === commentId && x.postId === postId);
    if (c) {
      c.text = clean;
      c.updatedAt = now;
    }
    const post = this.data.posts.find((p) => p.id === postId);
    const embedded = post && Array.isArray(post.comments)
      ? post.comments.find((x) => x.id === commentId)
      : null;
    if (embedded) {
      embedded.text = clean;
      embedded.updatedAt = now;
    }
    this.saveState();
    this._syncApi('PUT', `/api/posts/${encodeURIComponent(postId)}/comments/${encodeURIComponent(commentId)}`, { text: clean });
    this._broadcastLocal('comment:updated', { postId, commentId, text: clean, updatedAt: now });
    this.publish('comment:updated', { postId, commentId, text: clean, updatedAt: now });
    return c || embedded || null;
  }

  deleteComment(postId, commentId) {
    const toRemove = new Set([commentId]);
    let added = true;
    while (added) {
      added = false;
      (this.data.comments || []).forEach((c) => {
        const parent = c.parentCommentId || c.parentId;
        if (c.postId === postId && parent && toRemove.has(parent) && !toRemove.has(c.id)) {
          toRemove.add(c.id);
          added = true;
        }
      });
    }
    if (Array.isArray(this.data.comments)) {
      this.data.comments = this.data.comments.filter((c) => !(c.postId === postId && toRemove.has(c.id)));
    }
    const post = this.data.posts.find((p) => p.id === postId);
    if (post) {
      if (Array.isArray(post.comments)) {
        post.comments = post.comments.filter((c) => !toRemove.has(c.id));
      }
      post.commentsCount = Array.isArray(post.comments) ? post.comments.length : Math.max(0, (post.commentsCount || 1) - toRemove.size);
    }
    this.saveState();
    this._syncApi('DELETE', `/api/posts/${encodeURIComponent(postId)}/comments/${encodeURIComponent(commentId)}`);
    this._broadcastLocal('comment:deleted', { postId, commentId, removedIds: [...toRemove], commentsCount: post ? post.commentsCount : 0 });
    this.publish('comment:removed', { postId, removedIds: [...toRemove], commentsCount: post ? post.commentsCount : 0 });
    return true;
  }

  toggleCommentReaction(postId, commentId) {
    const currentUser = this.getCurrentUser();
    const uid = currentUser ? currentUser.id : 'u1';
    const c = (this.data.comments || []).find((x) => x.id === commentId && x.postId === postId);
    if (!c) return null;
    if (!c.reactions) c.reactions = { like: [] };
    if (!Array.isArray(c.reactions.like)) c.reactions.like = [];
    const idx = c.reactions.like.indexOf(uid);
    if (idx > -1) c.reactions.like.splice(idx, 1);
    else c.reactions.like.push(uid);

    const post = this.data.posts.find((p) => p.id === postId);
    const embedded = post && Array.isArray(post.comments)
      ? post.comments.find((x) => x.id === commentId)
      : null;
    if (embedded) embedded.reactions = { like: [...c.reactions.like] };

    this.saveState();
    this._syncApi('POST', `/api/posts/${encodeURIComponent(postId)}/comments/${encodeURIComponent(commentId)}/reactions`, {});
    this._broadcastLocal('comment:reacted', { postId, commentId, reactions: c.reactions });
    this.publish('comment:updated', { postId, commentId, reactions: c.reactions });
    return c;
  }

  sharePost(postId, options = {}) {
    const post = this.data.posts.find((p) => p.id === postId);
    if (!post) throw new Error(`Post with id "${postId}" not found`);

    post.sharesCount = (post.sharesCount || 0) + 1;

    let newPost = null;
    const currentUser = this.getCurrentUser();
    const currentUserId = currentUser ? currentUser.id : 'u1';

    if (options.groupId || options.type === 'group') {
      newPost = this.createPost({
        authorId: currentUserId,
        groupId: options.groupId || null,
        title: options.title || (post.title ? `[Shared] ${post.title}` : 'Shared Coursework'),
        content: options.content || options.thought || options.quote || `Shared coursework from ${post.courseCode || 'course'}`,
        courseCode: post.courseCode || 'GEN101',
        tags: Array.isArray(post.tags) ? [...post.tags, '#GroupShare'] : ['#GroupShare', '#Coursework'],
        codeSnippet: post.codeSnippet || null,
        originalPostId: post.id,
        originalPost: {
          id: post.id,
          title: post.title,
          authorId: post.authorId,
          courseCode: post.courseCode,
          content: post.content
        }
      });
      if (options.groupId) {
        const group = this.data.groups.find((g) => g.id === options.groupId);
        if (group) {
          group.postCount = (group.postCount || 0) + 1;
        }
      }
    } else if (options.type === 'feed' || options.quote || options.thought || options.toFeed || options.content) {
      const quoteText = options.quote || options.thought || options.content || '';
      newPost = this.createPost({
        authorId: currentUserId,
        title: options.title || (post.title ? `Quote: ${post.title}` : 'Shared Showcase'),
        content: quoteText,
        courseCode: post.courseCode || 'GEN101',
        tags: Array.isArray(post.tags)
          ? (post.tags.includes('#Shared') ? [...post.tags] : [...post.tags, '#Shared'])
          : ['#Coursework', '#Shared'],
        codeSnippet: post.codeSnippet || null,
        originalPostId: post.id,
        originalPost: {
          id: post.id,
          title: post.title,
          authorId: post.authorId,
          courseCode: post.courseCode,
          content: post.content
        }
      });
    }

    this.saveState();
    this._syncApi('POST', `/api/posts/${encodeURIComponent(postId)}/share`, {
      ...options,
      authorId: currentUserId,
      newPostId: newPost ? newPost.id : null
    });
    this.publish('posts:shared', { postId, options, post, newPost });
    this.publish('state:posts', this.data.posts);
    this.publish('posts:updated', this.data.posts);
    return newPost || post;
  }

  getCommentsForPost(postId) {
    const post = this.data.posts.find((p) => p.id === postId);
    const comments = (this.data.comments || [])
      .filter((c) => c.postId === postId)
      .sort((a, b) => new Date(a.createdAt) - new Date(b.createdAt));
    if (post && (!Array.isArray(post.comments) || post.comments.length !== comments.length)) {
      post.comments = comments;
    }
    return comments;
  }

  // ==========================================================================
  // Friends & Social Directory Services
  // ==========================================================================

  getFriends(userId) {
    const targetUserId = userId || (this.getCurrentUser() ? this.getCurrentUser().id : 'u1');
    const targetUser = this.data.users.find((u) => u.id === targetUserId);
    if (!targetUser || !targetUser.friends) return [];

    return this.data.users.filter((u) => targetUser.friends.includes(u.id));
  }

  getFriendRequests() {
    const currentUserId = this.getCurrentUser() ? this.getCurrentUser().id : 'u1';
    return {
      incoming: this.data.friendRequests.filter((fr) => fr.receiverId === currentUserId && fr.status === 'pending'),
      outgoing: this.data.friendRequests.filter((fr) => fr.senderId === currentUserId && fr.status === 'pending')
    };
  }

  sendFriendRequest(targetUserId) {
    const currentUserId = this.getCurrentUser() ? this.getCurrentUser().id : 'u1';
    if (currentUserId === targetUserId) return false;

    const currentUser = this.getUserById(currentUserId);
    if (currentUser && currentUser.friends && currentUser.friends.includes(targetUserId)) {
      return false;
    }

    const existing = this.data.friendRequests.find(
      (fr) =>
        fr.status === 'pending' &&
        ((fr.senderId === currentUserId && fr.receiverId === targetUserId) ||
          (fr.senderId === targetUserId && fr.receiverId === currentUserId))
    );
    if (existing) return false;

    const newRequest = {
      id: 'fr_' + Date.now().toString(36),
      senderId: currentUserId,
      receiverId: targetUserId,
      status: 'pending',
      createdAt: new Date().toISOString()
    };

    this.data.friendRequests.push(newRequest);
    this.saveState();
    this._syncApi('POST', '/api/friends/requests', {
      id: newRequest.id,
      senderId: currentUserId,
      targetUserId
    });
    this.publish('friendRequests:updated', this.getFriendRequests());
    return true;
  }

  respondFriendRequest(requestId, action = 'accept') {
    const req = this.data.friendRequests.find((fr) => fr.id === requestId);
    if (!req || req.status !== 'pending') return false;

    if (action === 'accept') {
      req.status = 'accepted';
      const sender = this.getUserById(req.senderId);
      const receiver = this.getUserById(req.receiverId);

      if (sender && !sender.friends.includes(req.receiverId)) {
        sender.friends.push(req.receiverId);
      }
      if (receiver && !receiver.friends.includes(req.senderId)) {
        receiver.friends.push(req.senderId);
      }
    } else {
      req.status = 'declined';
    }

    this.saveState();
    this._syncApi('POST', `/api/friends/requests/${encodeURIComponent(requestId)}/respond`, { action });
    this.publish('friendRequests:updated', this.getFriendRequests());
    this.publish('friends:updated', { senderId: req.senderId, receiverId: req.receiverId, action });
    return true;
  }

  searchUsers(query = '') {
    const users = Array.isArray(this.data.users) ? this.data.users : [];
    if (!query || typeof query !== 'string') return [...users];
    const q = query.trim().toLowerCase();
    if (!q) return [...users];

    return users.filter((u) => {
      const fields = [
        u.name,
        u.email,
        u.major,
        u.department,
        u.studentId,
        u.headline,
        u.year,
        u.location
      ];
      if (fields.some((f) => f && String(f).toLowerCase().includes(q))) return true;
      if (Array.isArray(u.skills) && u.skills.some((s) => String(s).toLowerCase().includes(q))) return true;
      if (Array.isArray(u.courses) && u.courses.some((c) => String(c).toLowerCase().includes(q))) return true;
      return false;
    });
  }

  removeFriend(targetUserId) {
    const currentUserId = this.getCurrentUser() ? this.getCurrentUser().id : 'u1';
    const currentUser = this.getUserById(currentUserId);
    const targetUser = this.getUserById(targetUserId);
    if (!currentUser || !targetUser) return false;

    if (Array.isArray(currentUser.friends)) {
      currentUser.friends = currentUser.friends.filter((id) => id !== targetUserId);
    }
    if (Array.isArray(targetUser.friends)) {
      targetUser.friends = targetUser.friends.filter((id) => id !== currentUserId);
    }

    this.saveState();
    this._syncApi('DELETE', `/api/friends/${encodeURIComponent(targetUserId)}`);
    this.publish('friends:updated', { senderId: currentUserId, receiverId: targetUserId, action: 'remove' });
    return true;
  }

  // ==========================================================================
  // Chat & Messaging Services
  // ==========================================================================

  getConversations() {
    const currentUserId = this.getCurrentUser() ? this.getCurrentUser().id : 'u1';
    return this.data.conversations
      .filter((c) => c.participants.includes(currentUserId))
      .sort((a, b) => new Date(b.lastMessageTimestamp) - new Date(a.lastMessageTimestamp));
  }

  getMessages(roomId) {
    return this.data.messages
      .filter((m) => m.conversationId === roomId)
      .sort((a, b) => new Date(a.timestamp) - new Date(b.timestamp));
  }

  sendMessage(roomId, text) {
    const currentUserId = this.getCurrentUser() ? this.getCurrentUser().id : 'u1';
    const cleanText = text.trim();
    if (!cleanText) throw new Error('Message text cannot be empty');

    const conversation = this.data.conversations.find((c) => c.id === roomId);
    if (!conversation) throw new Error(`Conversation ${roomId} not found`);

    const now = new Date().toISOString();
    const newMsg = {
      id: 'm_' + Date.now().toString(36) + '_' + Math.random().toString(36).substring(2, 7),
      conversationId: roomId,
      senderId: currentUserId,
      text: cleanText,
      timestamp: now
    };

    this.data.messages.push(newMsg);
    conversation.lastMessage = cleanText;
    conversation.lastMessageSnippet = cleanText;
    conversation.lastMessageTimestamp = now;

    this.saveState();
    this._syncApi('POST', `/api/chat/conversations/${encodeURIComponent(roomId)}/messages`, {
      id: newMsg.id,
      senderId: currentUserId,
      text: cleanText
    });
    this.publish('messages:sent', newMsg);
    this.publish('MESSAGE_SENT', newMsg);
    this.publish('conversations:updated', this.getConversations());
    return newMsg;
  }

  receivePeerMessage(roomId, senderId, text) {
    const cleanText = String(text || '').trim();
    if (!cleanText) return null;

    const conversation = this.data.conversations.find((c) => c.id === roomId);
    if (!conversation) return null;

    const now = new Date().toISOString();
    const replyMsg = {
      id: 'm_' + Date.now().toString(36) + '_' + Math.random().toString(36).substring(2, 7),
      conversationId: roomId,
      senderId,
      text: cleanText,
      timestamp: now
    };

    this.data.messages.push(replyMsg);
    conversation.lastMessage = cleanText;
    conversation.lastMessageSnippet = cleanText;
    conversation.lastMessageTimestamp = now;

    this.saveState();
    this._syncApi('POST', `/api/chat/conversations/${encodeURIComponent(roomId)}/messages`, {
      id: replyMsg.id,
      senderId,
      text: cleanText
    });
    this.publish('messages:sent', replyMsg);
    this.publish('MESSAGE_SENT', replyMsg);
    this.publish('conversations:updated', this.getConversations());
    return replyMsg;
  }

  startOrGetConversation(targetUserId) {
    const currentUserId = this.getCurrentUser() ? this.getCurrentUser().id : 'u1';
    if (!targetUserId || targetUserId === currentUserId) {
      const existing = this.getConversations();
      return existing[0] || null;
    }

    let room = this.data.conversations.find(
      (c) => Array.isArray(c.participants) &&
        c.participants.includes(currentUserId) &&
        c.participants.includes(targetUserId)
    );

    if (!room) {
      const targetUser = this.getUserById(targetUserId);
      const now = new Date().toISOString();
      room = {
        id: 'room_' + Date.now().toString(36) + '_' + Math.random().toString(36).substring(2, 6),
        type: 'direct',
        participants: [currentUserId, targetUserId],
        name: targetUser ? targetUser.name : 'Study Peer',
        lastMessage: 'Started a new academic conversation.',
        lastMessageSnippet: 'Started a new academic conversation.',
        lastMessageTimestamp: now,
        unreadCount: 0
      };
      this.data.conversations.unshift(room);
      this.saveState();
      this._syncApi('POST', '/api/chat/conversations', {
        id: room.id,
        targetUserId,
        currentUserId
      });
      this.publish('conversations:updated', this.getConversations());
    }
    return room;
  }

  markConversationRead(roomId) {
    const conversation = this.data.conversations.find((c) => c.id === roomId);
    if (!conversation) return false;
    if (conversation.unreadCount !== 0) {
      conversation.unreadCount = 0;
      this.saveState();
      this._syncApi('POST', `/api/chat/conversations/${encodeURIComponent(roomId)}/read`);
      this.publish('conversations:updated', this.getConversations());
    }
    return true;
  }

  // ==========================================================================
  // Groups Services
  // ==========================================================================

  getGroups() {
    return [...this.data.groups];
  }

  getGroupById(groupId) {
    return this.data.groups.find((g) => g.id === groupId) || null;
  }

  getGroupPosts(groupId) {
    return this.getPosts({ groupId });
  }

  createGroup(groupData = {}) {
    const currentUserId = this.getCurrentUser() ? this.getCurrentUser().id : 'u1';
    const newGroup = {
      id: 'g_' + Date.now().toString(36) + '_' + Math.random().toString(36).substring(2, 7),
      name: groupData.name ? groupData.name.trim() : 'New Academic Group',
      code: groupData.code ? groupData.code.trim().toUpperCase() : 'GROUP-' + Math.floor(100 + Math.random() * 900),
      category: groupData.category || 'Academic',
      description: groupData.description ? groupData.description.trim() : '',
      banner: groupData.banner || 'assets/images/cover-default.svg',
      members: [currentUserId],
      postCount: 0,
      creatorId: currentUserId,
      createdAt: new Date().toISOString()
    };

    this.data.groups.push(newGroup);
    this.saveState();
    this._syncApi('POST', '/api/groups', newGroup);
    this.publish('groups:created', newGroup);
    this.publish('groups:updated', this.data.groups);
    return newGroup;
  }

  toggleGroupMembership(groupId) {
    const group = this.data.groups.find((g) => g.id === groupId);
    if (!group) return false;

    const currentUserId = this.getCurrentUser() ? this.getCurrentUser().id : 'u1';
    const index = group.members.indexOf(currentUserId);

    if (index > -1) {
      group.members.splice(index, 1);
    } else {
      group.members.push(currentUserId);
    }

    this.saveState();
    this._syncApi('POST', `/api/groups/${encodeURIComponent(groupId)}/membership`);
    this.publish('groups:updated', this.data.groups);
    return true;
  }

  // ==========================================================================
  // Marketplace Services
  // ==========================================================================

  getMarketplaceItems(category) {
    let items = [...this.data.marketplace];
    if (category && category !== 'All') {
      items = items.filter((i) => i.category.toLowerCase() === category.toLowerCase());
    }
    return items.sort((a, b) => new Date(b.createdAt) - new Date(a.createdAt));
  }

  createMarketplaceItem(itemData = {}) {
    const currentUser = this.getCurrentUser();
    const safePrice = Math.max(0, parseFloat(itemData.price) || 0);
    const newItem = {
      id: 'item_' + Date.now().toString(36) + '_' + Math.random().toString(36).substring(2, 7),
      title: itemData.title ? itemData.title.trim() : 'Academic Listing',
      category: itemData.category || 'Textbooks',
      price: safePrice,
      condition: itemData.condition || 'Good',
      courseCode: itemData.courseCode ? itemData.courseCode.trim().toUpperCase() : 'GEN101',
      sellerId: currentUser ? currentUser.id : 'u1',
      sellerName: currentUser ? currentUser.name : 'Harry Thorne',
      description: itemData.description ? itemData.description.trim() : '',
      image: itemData.image || 'assets/images/project-1.svg',
      status: 'available',
      isSold: false,
      createdAt: new Date().toISOString()
    };

    this.data.marketplace.unshift(newItem);
    this.saveState();
    this._syncApi('POST', '/api/marketplace', newItem);
    this.publish('marketplace:created', newItem);
    this.publish('marketplace:updated', this.data.marketplace);
    this.publish('MARKETPLACE_UPDATED', this.data.marketplace);
    return newItem;
  }

  updateProductStatus(itemId, status = 'available') {
    const item = this.data.marketplace.find((i) => i.id === itemId);
    if (!item) return null;

    item.status = status;
    item.isSold = status === 'sold';
    this.saveState();
    this._syncApi('PATCH', `/api/marketplace/${encodeURIComponent(itemId)}/status`, { status });
    this.publish('marketplace:updated', this.data.marketplace);
    this.publish('MARKETPLACE_UPDATED', this.data.marketplace);
    return item;
  }

  // ==========================================================================
  // Ads Manager Services
  // ==========================================================================

  getAdCampaigns() {
    return [...this.data.adCampaigns];
  }

  getActiveAds(placement = null) {
    return this.data.adCampaigns.filter((ad) => {
      if (ad.status !== 'active') return false;
      if (!placement) return true;
      const adPlacement = ad.placement || 'feed';
      return adPlacement === placement || adPlacement === 'all';
    });
  }

  createAdCampaign(campaignData = {}) {
    const currentUser = this.getCurrentUser();
    const newCampaign = {
      id: 'ad_' + Date.now().toString(36) + '_' + Math.random().toString(36).substring(2, 7),
      title: campaignData.title ? campaignData.title.trim() : 'Campus Showcase Ad',
      sponsorName: campaignData.sponsorName ? campaignData.sponsorName.trim() : (currentUser ? currentUser.name : 'University Sponsor'),
      tagline: campaignData.tagline ? campaignData.tagline.trim() : '',
      targetAudience: campaignData.targetAudience || 'All Students',
      placement: campaignData.placement || 'feed',
      budgetTotal: parseFloat(campaignData.budgetTotal ?? campaignData.budget) || 100.00,
      budgetSpent: 0.00,
      clicks: 0,
      impressions: 0,
      status: 'active',
      ctaText: campaignData.ctaText || 'Learn More',
      ctaLink: campaignData.ctaLink || '#',
      badge: campaignData.badge || 'Sponsored',
      image: campaignData.image || 'assets/images/cover-default.svg',
      createdAt: new Date().toISOString()
    };

    this.data.adCampaigns.unshift(newCampaign);
    this.saveState();
    this._syncApi('POST', '/api/ads', newCampaign);
    this.publish('ads:created', newCampaign);
    this.publish('ads:updated', this.data.adCampaigns);
    return newCampaign;
  }

  createAd(campaignData = {}) {
    return this.createAdCampaign(campaignData);
  }

  recordAdImpression(adId) {
    const ad = this.data.adCampaigns.find((a) => a.id === adId);
    if (!ad) return null;
    ad.impressions = (ad.impressions || 0) + 1;
    this.saveState();
    this._syncApi('POST', `/api/ads/${encodeURIComponent(adId)}/impression`);
    this.publish('ads:updated', this.data.adCampaigns);
    return ad;
  }

  recordAdClick(adId) {
    const ad = this.data.adCampaigns.find((a) => a.id === adId);
    if (!ad) return null;
    ad.clicks = (ad.clicks || 0) + 1;
    ad.budgetSpent = Math.min(ad.budgetTotal || 100, Number(((ad.budgetSpent || 0) + 0.35).toFixed(2)));
    this.saveState();
    this._syncApi('POST', `/api/ads/${encodeURIComponent(adId)}/click`);
    this.publish('ads:updated', this.data.adCampaigns);
    return ad;
  }

  // ==========================================================================
  // Orders & Checkout Services
  // ==========================================================================

  getOrders() {
    const currentUserId = this.getCurrentUser() ? this.getCurrentUser().id : 'u1';
    return this.data.orders.filter((o) => o.userId === currentUserId);
  }

  createOrder(orderData = {}) {
    const currentUser = this.getCurrentUser();
    const itemIds = Array.isArray(orderData.itemIds)
      ? [...orderData.itemIds]
      : (orderData.itemId ? [orderData.itemId] : []);

    let computedAmount = parseFloat(orderData.amount ?? orderData.total);
    let resolvedTitle = orderData.itemTitle;

    if (itemIds.length > 0) {
      const matchedItems = this.data.marketplace.filter((i) => itemIds.includes(i.id));
      if (!resolvedTitle && matchedItems.length > 0) {
        resolvedTitle = matchedItems.map((i) => i.title).join(', ');
      }
      if (Number.isNaN(computedAmount)) {
        computedAmount = matchedItems.reduce((sum, i) => sum + (parseFloat(i.price) || 0), 0);
      }
      matchedItems.forEach((item) => {
        item.status = 'sold';
        item.isSold = true;
      });
    }

    if (orderData.adId) {
      const ad = this.data.adCampaigns.find((a) => a.id === orderData.adId);
      if (ad) {
        const boostAmount = Math.max(0, Number.isNaN(computedAmount) ? 25 : computedAmount);
        ad.budgetTotal = Number(((ad.budgetTotal || 0) + boostAmount).toFixed(2));
        if (!resolvedTitle) resolvedTitle = `Ad Campaign Boost: ${ad.title}`;
      }
    }

    const txnSuffix = Date.now().toString(36).toUpperCase().slice(-5) + Math.floor(100 + Math.random() * 900);
    const newOrder = {
      id: 'ord-' + Math.floor(1000 + Math.random() * 9000),
      transactionId: 'TXN-' + txnSuffix,
      userId: currentUser ? currentUser.id : 'u1',
      itemId: orderData.itemId || itemIds[0] || null,
      itemIds,
      adId: orderData.adId || null,
      itemTitle: resolvedTitle || 'Academic Resource Item',
      amount: Math.max(0, Number.isNaN(computedAmount) ? 0 : Number(computedAmount.toFixed(2))),
      paymentMethod: orderData.paymentMethod || 'Student Campus Card',
      deliveryType: orderData.deliveryType || 'Campus Pickup',
      status: 'Completed',
      createdAt: new Date().toISOString()
    };

    this.data.orders.unshift(newOrder);
    this.saveState();
    this._syncApi('POST', '/api/orders', newOrder);
    this.publish('orders:created', newOrder);
    this.publish('orders:updated', this.data.orders);
    this.publish('ORDER_COMPLETED', newOrder);
    if (itemIds.length > 0) {
      this.publish('marketplace:updated', this.data.marketplace);
      this.publish('MARKETPLACE_UPDATED', this.data.marketplace);
    }
    if (orderData.adId) {
      this.publish('ads:updated', this.data.adCampaigns);
    }
    return newOrder;
  }

  // ==========================================================================
  // v3.0.0: Notifications, Bookmarks, Skill Endorsements & Opportunities
  // ==========================================================================

  getNotifications() {
    const uid = this.data.currentUserId;
    const list = Array.isArray(this.data.notifications) ? this.data.notifications : [];
    return list
      .filter((n) => !uid || n.userId === uid)
      .sort((a, b) => new Date(b.createdAt) - new Date(a.createdAt));
  }

  getUnreadNotificationsCount() {
    return this.getNotifications().filter((n) => !n.isRead).length;
  }

  markNotificationRead(notificationId) {
    if (!Array.isArray(this.data.notifications)) return;
    const target = this.data.notifications.find((n) => n.id === notificationId);
    if (!target) return;
    target.isRead = true;
    this.saveState();
    this._syncApi('POST', `/api/notifications/${encodeURIComponent(notificationId)}/read`);
    this.publish('notifications:updated', this.getNotifications());
  }

  markAllNotificationsRead() {
    if (!Array.isArray(this.data.notifications)) return;
    const uid = this.data.currentUserId;
    this.data.notifications.forEach((n) => {
      if (!uid || n.userId === uid) n.isRead = true;
    });
    this.saveState();
    this._syncApi('POST', '/api/notifications/read-all');
    this.publish('notifications:updated', this.getNotifications());
  }

  getSavedPostIds() {
    const user = this.getCurrentUser();
    if (!user) return [];
    return Array.isArray(user.savedPostIds) ? user.savedPostIds : [];
  }

  isPostBookmarked(postId) {
    return this.getSavedPostIds().includes(postId);
  }

  getSavedPosts() {
    const saved = new Set(this.getSavedPostIds());
    return this.data.posts
      .filter((p) => saved.has(p.id))
      .sort((a, b) => new Date(b.createdAt) - new Date(a.createdAt));
  }

  toggleBookmark(postId) {
    const user = this.getCurrentUser();
    if (!user) return false;
    if (!Array.isArray(user.savedPostIds)) user.savedPostIds = [];
    const idx = user.savedPostIds.indexOf(postId);
    let saved = false;
    if (idx >= 0) {
      user.savedPostIds.splice(idx, 1);
      saved = false;
    } else {
      user.savedPostIds.unshift(postId);
      saved = true;
    }
    this.saveState();
    this._syncApi('POST', `/api/posts/${encodeURIComponent(postId)}/bookmark`);
    this.publish('bookmarks:updated', user.savedPostIds);
    this.publish('user:updated', user);
    return saved;
  }

  endorseSkill(targetUserId, skill) {
    const current = this.getCurrentUser();
    if (!current || !skill || current.id === targetUserId) return null;
    const target = this.data.users.find((u) => u.id === targetUserId);
    if (!target) return null;

    if (!target.skillEndorsements || typeof target.skillEndorsements !== 'object') {
      target.skillEndorsements = {};
    }
    const existingKey = Object.keys(target.skillEndorsements).find(
      (k) => k.toLowerCase() === String(skill).toLowerCase()
    ) || skill;
    if (!Array.isArray(target.skillEndorsements[existingKey])) {
      target.skillEndorsements[existingKey] = [];
    }

    const list = target.skillEndorsements[existingKey];
    const idx = list.indexOf(current.id);
    let endorsed = false;
    if (idx >= 0) {
      list.splice(idx, 1);
      endorsed = false;
    } else {
      list.push(current.id);
      endorsed = true;
    }
    this.saveState();
    this._syncApi('POST', `/api/users/${encodeURIComponent(targetUserId)}/skills/endorse`, { skill: existingKey });
    this.publish('user:updated', target);
    return { endorsed, count: list.length, user: target };
  }

  getOpportunities(filterType = 'all', query = '') {
    let list = Array.isArray(this.data.opportunities) ? [...this.data.opportunities] : [];
    if (filterType && filterType !== 'all') {
      list = list.filter((o) => String(o.type || '').toLowerCase() === filterType.toLowerCase());
    }
    if (query && query.trim()) {
      const q = query.trim().toLowerCase();
      list = list.filter((o) =>
        (o.title && o.title.toLowerCase().includes(q)) ||
        (o.organization && o.organization.toLowerCase().includes(q)) ||
        (o.description && o.description.toLowerCase().includes(q)) ||
        (Array.isArray(o.requiredSkills) && o.requiredSkills.some((s) => s.toLowerCase().includes(q)))
      );
    }
    return list.sort((a, b) => new Date(b.createdAt) - new Date(a.createdAt));
  }

  createOpportunity(data = {}) {
    const current = this.getCurrentUser();
    const opp = {
      id: 'opp_' + Date.now().toString(36) + '_' + Math.random().toString(36).slice(2, 6),
      title: String(data.title || '').trim(),
      organization: String(data.organization || '').trim(),
      type: data.type || 'Internship',
      location: String(data.location || 'Campus / Hybrid').trim(),
      stipend: String(data.stipend || 'Academic Credit').trim(),
      description: String(data.description || '').trim(),
      deadline: data.deadline || new Date(Date.now() + 30 * 86400000).toISOString().slice(0, 10),
      requiredSkills: Array.isArray(data.requiredSkills) ? data.requiredSkills : [],
      postedById: current ? current.id : 'u1',
      postedByName: current ? current.name : 'Campus Member',
      applicantIds: [],
      createdAt: new Date().toISOString()
    };
    if (!Array.isArray(this.data.opportunities)) this.data.opportunities = [];
    this.data.opportunities.unshift(opp);
    this.saveState();
    this._syncApi('POST', '/api/opportunities', opp);
    this.publish('opportunities:updated', this.data.opportunities);
    return opp;
  }

  applyToOpportunity(oppId) {
    const current = this.getCurrentUser();
    if (!current || !Array.isArray(this.data.opportunities)) return null;
    const opp = this.data.opportunities.find((o) => o.id === oppId);
    if (!opp) return null;
    if (!Array.isArray(opp.applicantIds)) opp.applicantIds = [];
    const newlyApplied = !opp.applicantIds.includes(current.id);
    if (newlyApplied) opp.applicantIds.push(current.id);
    this.saveState();
    this._syncApi('POST', `/api/opportunities/${encodeURIComponent(oppId)}/apply`);
    this.publish('opportunities:updated', this.data.opportunities);
    return { newlyApplied, opportunity: opp };
  }

  deleteOpportunity(oppId) {
    if (!Array.isArray(this.data.opportunities)) return false;
    const idx = this.data.opportunities.findIndex((o) => o.id === oppId);
    if (idx === -1) return false;
    this.data.opportunities.splice(idx, 1);
    this.saveState();
    this._syncApi('DELETE', `/api/opportunities/${encodeURIComponent(oppId)}`);
    this.publish('opportunities:updated', this.data.opportunities);
    return true;
  }
}

// Export singleton instance as default application store
export const state = new StateManager();
export const store = state;
export const Store = StateManager;

state.store = state;
state.state = state;
state.Store = StateManager;
state.StateManager = StateManager;
state.init = function() {
  return this.loadState();
};
state.save = function() {
  return this.saveState();
};

export default state;
