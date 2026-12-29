# CampusConnect — Academic Coursework Showcase Platform

A full-stack academic coursework showcase social media web application combining a **zero-dependency responsive HTML5 / CSS3 / ES6+ frontend** with an **ASP.NET Core (.NET 10) REST API backend**.

---

## Architecture Overview

- **Frontend (Root Directory)**: Pure HTML5, CSS3 Custom Properties (with Light/Dark mode and 3-tier responsive breakpoints), and vanilla ES6+ JavaScript modules across **9 views**:
  - `index.html` — Main Coursework Feed, Post Composer, Filter Tabs, Multi-Reactions, Nested Comments, Share Modal, Sponsored Ads
  - `pages/auth.html` — Tabbed Sign In & Sign Up with PBKDF2/JWT authentication & one-click demo profiles
  - `pages/profile.html` — Academic Profile, Timeline, Project Showcases, About, Cohort Peers, & Edit Profile modal
  - `pages/friends.html` — Live Peer Directory Search, Department Filters, Friend Requests Queue, & Network Summary
  - `pages/chat.html` — Real-Time Responsive Split-Pane Messenger with Typing Indicator & Simulated Peer Replies
  - `pages/groups.html` — Academic Study Groups Discovery, Membership Toggle, Create Group modal, & Group Feed
  - `pages/marketplace.html` — Campus Marketplace Catalog, Category Filters, Product Detail Modal, & Listing Creator
  - `pages/ads-manager.html` — Sponsored Campaigns KPIs, Builder with Reach Estimator, & Live Placement Preview
  - `pages/checkout.html` — Checkout & Billing supporting Credit/Debit Card Preview, Student Wallet, Receipts (`TXN-...`), & Order History

- **Backend (`backend/CampusConnect.sln` + `backend/CampusConnect.Api`)**:
  - ASP.NET Core Web API targeting **`.NET 10.0`** with zero external NuGet dependencies
  - **Security & Hardening (`v2.1.0`)**: PBKDF2-SHA256 salted password hashing (100,000 iterations, constant-time compare), HS256 Bearer JWT authentication (`jti`/`nbf`/`exp` + anti-spoofing & ownership authorization), static-asset allowlist blocking `backend/`, `tests/`, and dotfiles, global JSON exception middleware, 2 MB request body cap, security response headers, URI scheme & finite-money sanitization, and double-spend `409 Conflict` protection
  - **Persistence**: Thread-safe atomic JSON database store (`App_Data/campusconnect.db.json`) with deep-cloned snapshots, stale temp-file cleanup, self-healing schema repair, and auto-seeding across all 10 domain entities
  - **Unified Hosting**: Serves both `/api/*` REST endpoints and static frontend assets from `http://localhost:5000`
  - **Offline Resilience**: `js/services/apiClient.js` auto-discovers the `.NET` API (`/api/health` or `http://localhost:5000/api/health`), keeps JWT tokens scoped per user, queues mutations sequentially, and falls back gracefully to LocalStorage when opened offline

---

## Quickstart (Full-Stack .NET Server)

```powershell
# Build the .NET 10 solution
dotnet build backend/CampusConnect.sln

# Run the unified full-stack server (API + Frontend on http://localhost:5000)
dotnet run --project backend/CampusConnect.Api --urls http://localhost:5000
```

Open **http://localhost:5000** in your browser. The navbar displays **`.NET API Live`** when connected.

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

Full interactive HTML API explorer available in the browser at **`GET http://localhost:5000/api/docs`** (add `?format=json` or `Accept: application/json` for raw JSON).

| Domain | Endpoints |
| --- | --- |
| System | `GET /api/health`, `GET /api/bootstrap`, `POST /api/system/reset`, `GET /api/docs` |
| Auth | `POST /api/auth/login`, `POST /api/auth/register`, `POST /api/auth/demo-token`, `GET /api/auth/me`, `POST /api/auth/change-password` |
| Users | `GET /api/users?q=&major=`, `GET /api/users/{id}`, `PUT /api/users/{id}` |
| Posts | `GET /api/posts`, `GET /api/posts/{id}`, `POST /api/posts`, `PUT /api/posts/{id}`, `DELETE /api/posts/{id}`, `POST /api/posts/{id}/reactions`, `GET/POST /api/posts/{id}/comments`, `POST /api/posts/{postId}/comments/{commentId}/reactions`, `DELETE /api/posts/{postId}/comments/{commentId}`, `POST /api/posts/{id}/share` |
| Friends | `GET /api/friends`, `GET /api/friends/requests`, `POST /api/friends/requests`, `POST /api/friends/requests/{requestId}/respond`, `DELETE /api/friends/requests/{requestId}`, `DELETE /api/friends/{targetUserId}` |
| Chat | `GET/POST /api/chat/conversations`, `GET/POST /api/chat/conversations/{roomId}/messages`, `POST /api/chat/conversations/{roomId}/read` |
| Groups | `GET /api/groups`, `GET /api/groups/{id}`, `GET /api/groups/{id}/posts`, `POST /api/groups`, `PUT /api/groups/{id}`, `DELETE /api/groups/{id}`, `POST /api/groups/{id}/membership` |
| Marketplace | `GET /api/marketplace?category=`, `GET /api/marketplace/{id}`, `POST /api/marketplace`, `PUT /api/marketplace/{id}`, `DELETE /api/marketplace/{id}`, `PATCH /api/marketplace/{id}/status` |
| Ads | `GET /api/ads?activeOnly=&placement=`, `GET /api/ads/{id}`, `POST /api/ads`, `PATCH /api/ads/{id}/status`, `DELETE /api/ads/{id}`, `POST /api/ads/{id}/impression`, `POST /api/ads/{id}/click` |
| Orders | `GET /api/orders`, `GET /api/orders/{id}`, `POST /api/orders` |

---

## Automated Verification

```powershell
# 1. Frontend 4-tier E2E suite (164 tests across M0–M11)
node tests/e2e/test_runner.js --strict

# 2. Full-stack ASP.NET Core HTTP & static-hosting integration suite
#    (requires the .NET API running on http://localhost:5000)
node tests/backend_integration_test.js
```
