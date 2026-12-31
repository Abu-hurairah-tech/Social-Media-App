# CampusConnect — Editorial Academic Showcase (`v4.0.0`)

A full-stack academic networking & coursework showcase web application combining an **"Editorial Warm Dark" zero-dependency HTML5 / CSS3 / ES6+ frontend** (inspired by Read.cv, Linear, and Arc Browser) with a hardened **ASP.NET Core (`.NET 10`) REST API backend**.

---

## What's New in `v4.0.0`

- **"Editorial Warm Dark" Art-Direction Overhaul**:
  - Deep warm obsidian canvas (`#0D0C0B`) with tactile `2.6%` SVG film-grain overlay, `#161412` elevated hairline surfaces (`1px solid rgba(244, 240, 232, 0.08)`), warm cream primary text (`#F4F0E8`), warm stone secondary text (`#9B9589`), and disciplined **Electric Vermilion (`#FF4D2D`)** accents.
  - **Editorial Typography**: `Instrument Serif` (regular & italic) for headlines and showcase titles, `Plus Jakarta Sans` for UI/body copy, and `JetBrains Mono` for course codes, timestamps, deadlines, and code snippets.
  - **Typographic Monogram Avatars & Darkroom Schematic Plates**: Replaced all generic silhouette SVGs and cartoon banners with serif monogram plates (`HT`, `ER`, `MV`, `PS`, `LG`) and vector engineering schematics (`project-1.svg`..`project-4.svg`, `cover-default.svg`).
  - **Immersive Editorial Login Gateway**: Oversized `Instrument Serif` staggered headline, architectural hairline grid, 3 floating tilted student artifact preview cards, sleek Sign-In dock, and compact One-Click Demo mini-badges.
  - **Minimal Left Rail + `⌘K` Command Palette**: Clean vertical navigation rail with `#FF4D2D` active indicator bar, top command bar with live search & `⌘K` (`Ctrl+K`) quick-jump palette (`js/components/commandPalette.js`), collapsible composer, sliding filter tab indicator, syntax-highlighted code artifact frames with line numbers & `Copy`, and right-rail typographic ledger with vermilion urgency dots and hover-reveal `Apply →` actions.
  - **CSP Update**: Updated `Content-Security-Policy` in `SecurityMiddleware.cs` to allow Google Fonts (`Instrument Serif`, `Plus Jakarta Sans`, `JetBrains Mono`).

## Previous Release Highlights (`v3.0.0`–`v3.0.1`)

- **LinkedIn-Class Responsive UI Redesign**:
  - Warm neutral canvas (`#f4f2ee`), crisp flat-bordered `#ffffff` cards, signature LinkedIn blue (`#0a66c2`) crest & pill actions, and polished charcoal dark mode (`[data-theme="dark"]`).
  - Desktop icon-over-label top navigation bar (`Home`, `Network`, `Groups`, `Market`, `Messaging`, `Alerts`, `Me ▾`), left-rail **Profile Identity Card** with cover strip & overlapping avatar, and responsive mobile drawer + safe-area bottom tab bar (`320px`, `390px`, `820px`, `1280px+`).
- **Enterprise Security & Authentication**:
  - **RFC 6238 TOTP Two-Factor Authentication** (pure C# Base32 + HMAC-SHA1) with **6 single-use recovery codes** (`XXXX-XXXX`), `202 Accepted` MFA login challenge, and live **Security Center** modal.
  - **Rotating Refresh Tokens** & **server-side session management** with immediate JWT revocation on sign-out (`/api/auth/logout`, `/api/auth/logout-all`, `/api/auth/sessions`).
  - **5-attempt brute-force account lockout** (`423 Locked`), **per-IP sliding-window rate limiting** (`429 Too Many Requests`), and **Security Audit Log** (`/api/auth/audit-log`).
  - **Hardened HTTP headers**: `Content-Security-Policy`, `Permissions-Policy`, `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, `X-XSS-Protection: 0`, plus static-asset allowlist blocking `backend/`, `tests/`, `Dockerfile`, and dotfiles.
- **4 New Full-Stack Campus Domains**:
  - **Notifications** (`/api/notifications*`) with live navbar bell popover and `Mark all read`.
  - **Saved Posts / Bookmarks** (`/api/posts/saved`, `POST /api/posts/{id}/bookmark`) with `Save` button & `Saved` feed filter tab.
  - **Skill Endorsements** (`POST /api/users/{id}/skills/endorse`) with interactive profile UI and `"Open to Research & Internships"` badge.
  - **Research & Internship Opportunities Board** (`/api/opportunities*`) with Easy Apply, `+ Post Role`, and feed right-rail widget.
  - **Unified Cross-Entity Search** (`GET /api/search?q=`) across people, coursework, groups, marketplace, and opportunities.
- **Cloud-Ready Docker Deployment**:
  - Multi-stage root `Dockerfile` + `.dockerignore` with `PORT`, `CAMPUS_JWT_SECRET`, `CAMPUS_ALLOWED_ORIGINS`, and `CAMPUS_ALLOW_DEMO_SESSION` environment variable support.

---

## Architecture Overview

- **Frontend (Root Directory)**: Pure HTML5, CSS3 Custom Properties (Light/Dark mode, responsive breakpoints), and vanilla ES6+ JavaScript modules across **9 views**:
  - `index.html` — Feed, Composer, Filter Tabs (`All`, `My Courses`, `Top Rated`, `Projects`, `Saved`), Multi-Reactions, Bookmarks, Copy-Code Snippets, Nested Comments, Repost Modal, Opportunities & Sponsored Widgets
  - `pages/auth.html` — Sign In / Sign Up with PBKDF2/JWT auth, **TOTP 2FA challenge box**, & one-click demo profiles
  - `pages/profile.html` — LinkedIn-style Profile, Timeline, Project Showcases, About + **Interactive Skill Endorsements**, Cohort Peers, & Edit Profile
  - `pages/friends.html` — Live Peer Directory Search, Department Filters, Requests Queue, & Network Summary
  - `pages/chat.html` — Responsive Split-Pane Messenger with per-user unread counts & typing indicators
  - `pages/groups.html` — Academic Study Groups Discovery, Membership Toggle, Create Group, & Group Feed
  - `pages/marketplace.html` — Campus Marketplace Catalog, Category Filters, Detail Modal, & Listing Creator
  - `pages/ads-manager.html` — Sponsored Campaigns KPIs, Builder, & Live Placement Preview
  - `pages/checkout.html` — Checkout & Billing with Card Preview, Student Wallet, Receipts (`TXN-...`), & Order History

- **Backend (`backend/CampusConnect.sln` + `backend/CampusConnect.Api`)**:
  - ASP.NET Core Web API targeting **`.NET 10.0`** with zero external NuGet packages
  - Thread-safe atomic JSON database store (`App_Data/campusconnect.db.json`) with deep-cloned snapshots, Windows NTFS retry handling, stale temp-file cleanup, self-healing schema repair, and auto-seeding
  - Unified hosting serving both `/api/*` REST endpoints and static frontend assets from `http://localhost:5000`
  - Offline resilience: `js/services/apiClient.js` auto-discovers the `.NET` API, handles automatic `401` refresh-token rotation, queues mutations sequentially, and falls back gracefully to LocalStorage when offline

---

## Quickstart

### Local `.NET 10` Server
```powershell
dotnet build backend/CampusConnect.sln
dotnet run --project backend/CampusConnect.Api --urls http://localhost:5000
```
Open **http://localhost:5000**. Open `Me ▾` to confirm **`.NET API Live`**.

### Docker Container (Production)
```powershell
docker build -t campusconnect:v3 .
docker run -p 8080:8080 `
  -e CAMPUS_JWT_SECRET="replace-with-a-random-32-plus-character-secret-key" `
  -e CAMPUS_ALLOWED_ORIGINS="https://your-domain.example" `
  -e CAMPUS_ALLOW_DEMO_SESSION="false" `
  campusconnect:v3
```

| Environment Variable | Purpose |
| --- | --- |
| `PORT` | HTTP port to bind (`0.0.0.0:{PORT}`; defaults to `5000` locally, `8080` in Docker) |
| `CAMPUS_JWT_SECRET` | HS256 signing key override (must be `>= 32` bytes) |
| `CAMPUS_ALLOWED_ORIGINS` | Comma-separated allowed CORS origins |
| `CAMPUS_ALLOW_DEMO_SESSION` | Enable/disable demo token issuance (`false` by default in Production) |

### Demo Accounts (Password: `Password123!`)
| Name | Email | Student ID | Major |
| --- | --- | --- | --- |
| Harry Thorne | `harry@univ.edu` | `PU-2023-CS042` | Computer Science |
| Elena Rostova | `elena@univ.edu` | `PU-2022-AI018` | Artificial Intelligence |
| Marcus Vance | `marcus@univ.edu` | `PU-2024-SE089` | Software Engineering |
| Priya Sharma | `priya@univ.edu` | `PU-2023-BI031` | Bioinformatics |
| Liam Gallagher | `liam@univ.edu` | `PU-2022-CY009` | Cybersecurity |

---

## REST API Endpoints (Summary)

Interactive HTML explorer at **`GET http://localhost:5000/api/docs`** (add `?format=json` or `Accept: application/json` for raw JSON).

| Domain | Endpoints |
| --- | --- |
| System | `GET /api/health`, `GET /api/bootstrap`, `POST /api/system/reset`, `GET /api/docs` |
| Auth & Security | `POST /api/auth/login`, `POST /api/auth/register`, `POST /api/auth/demo-token`, `GET /api/auth/me`, `POST /api/auth/refresh`, `POST /api/auth/logout`, `POST /api/auth/logout-all`, `GET /api/auth/sessions`, `DELETE /api/auth/sessions/{id}`, `GET /api/auth/audit-log`, `POST /api/auth/2fa/setup`, `POST /api/auth/2fa/enable`, `POST /api/auth/2fa/disable`, `POST /api/auth/change-password` |
| Notifications | `GET /api/notifications`, `POST /api/notifications/{id}/read`, `POST /api/notifications/read-all` |
| Opportunities | `GET /api/opportunities?type=&q=`, `POST /api/opportunities`, `POST /api/opportunities/{id}/apply`, `DELETE /api/opportunities/{id}` |
| Search | `GET /api/search?q=` |
| Users | `GET /api/users?q=&major=`, `GET /api/users/{id}`, `PUT /api/users/{id}`, `POST /api/users/{id}/skills/endorse` |
| Posts | `GET /api/posts`, `GET /api/posts/saved`, `GET /api/posts/{id}`, `POST /api/posts`, `PUT /api/posts/{id}`, `DELETE /api/posts/{id}`, `POST /api/posts/{id}/bookmark`, `POST /api/posts/{id}/reactions`, `GET/POST /api/posts/{id}/comments`, `POST /api/posts/{postId}/comments/{commentId}/reactions`, `DELETE /api/posts/{postId}/comments/{commentId}`, `POST /api/posts/{id}/share` |
| Friends | `GET /api/friends`, `GET /api/friends/requests`, `POST /api/friends/requests`, `POST /api/friends/requests/{requestId}/respond`, `DELETE /api/friends/requests/{requestId}`, `DELETE /api/friends/{targetUserId}` |
| Chat | `GET/POST /api/chat/conversations`, `GET/POST /api/chat/conversations/{roomId}/messages`, `POST /api/chat/conversations/{roomId}/read` |
| Groups | `GET /api/groups`, `GET /api/groups/{id}`, `GET /api/groups/{id}/posts`, `POST /api/groups`, `PUT /api/groups/{id}`, `DELETE /api/groups/{id}`, `POST /api/groups/{id}/membership` |
| Marketplace | `GET /api/marketplace?category=`, `GET /api/marketplace/{id}`, `POST /api/marketplace`, `PUT /api/marketplace/{id}`, `DELETE /api/marketplace/{id}`, `PATCH /api/marketplace/{id}/status` |
| Ads | `GET /api/ads?activeOnly=&placement=`, `GET /api/ads/{id}`, `POST /api/ads`, `PATCH /api/ads/{id}/status`, `DELETE /api/ads/{id}`, `POST /api/ads/{id}/impression`, `POST /api/ads/{id}/click` |
| Orders | `GET /api/orders`, `GET /api/orders/{id}`, `POST /api/orders` |

---

## Automated Verification

```powershell
# 1. Frontend 4-tier E2E suite (164/164 tests across M0–M11)
node tests/e2e/test_runner.js --strict

# 2. Full-stack ASP.NET Core HTTP, auth/2FA, security & domain suite (25/25 tests)
#    (requires the .NET API running on http://localhost:5000)
node tests/backend_integration_test.js
```
