<div align="center">

# CampusConnect `v5.0.0`

### Editorial Academic Networking, Coursework Showcase & Real-Time Campus Platform

*Built for **Punjab University — 5th Semester Web Technologies Capstone***

<p>
  <img src="https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 10" />
  <img src="https://img.shields.io/badge/EF_Core_10-SQLite_WAL-003B57?style=for-the-badge&logo=sqlite&logoColor=white" alt="EF Core 10 SQLite WAL" />
  <img src="https://img.shields.io/badge/Frontend-Vanilla_ES6+-F7DF1E?style=for-the-badge&logo=javascript&logoColor=black" alt="Vanilla ES6+" />
  <img src="https://img.shields.io/badge/Realtime-SSE_Push-FF4D2D?style=for-the-badge" alt="Server-Sent Events" />
  <img src="https://img.shields.io/badge/2FA-RFC_6238_+_Local_QR-10B981?style=for-the-badge" alt="TOTP 2FA" />
  <img src="https://img.shields.io/badge/Security-RBAC_+_CSP-0F172A?style=for-the-badge" alt="RBAC and CSP" />
  <img src="https://img.shields.io/badge/Docker-Ready-2496ED?style=for-the-badge&logo=docker&logoColor=white" alt="Docker Ready" />
  <img src="https://img.shields.io/badge/Tests-164_E2E_+_32_API-16A34A?style=for-the-badge" alt="Tests Passing" />
</p>

**[Live Demo (Railway)](https://campusconnect-pu.up.railway.app/) · [API Explorer (`/api/docs`)](https://campusconnect-pu.up.railway.app/api/docs) · [Backup Blueprint (`render.yaml`)](./render.yaml)**

</div>

---

## Executive Overview

**CampusConnect** is a full-stack academic social & coursework showcase platform crafted with an **"Editorial Warm Dark"** zero-framework frontend (`HTML5`, `CSS3 Custom Properties`, `ES6+ Modules`) paired with a hardened **ASP.NET Core (`.NET 10`) REST API** backed by a **normalized SQLite relational database via Entity Framework Core 10 (WAL mode)**.

Every major feature expected of a production web platform is implemented end-to-end:

- **Normalized Relational Storage** (`EF Core 10` + `SQLite` in WAL mode with foreign keys, composite keys, indexes, and a migration ledger) with automatic one-time import from legacy `campusconnect.db.json`.
- **Real-Time Everything (SSE)** — new posts, comments, comment edits/deletions, reactions, shares, direct messages, live typing indicators, read receipts (`✓✓ Seen`), friend requests, moderation reports, and toast notifications arrive instantly with zero page refreshes (plus `BroadcastChannel` fallback across local tabs).
- **Enterprise-Grade Security** — PBKDF2 password hashing, HS256 JWTs with role claims, rotating refresh tokens, immediate server-side session revocation, **RFC 6238 TOTP 2FA with a locally generated ISO/IEC 18004 SVG QR code** (secrets never leave your browser), 6 single-use recovery codes, 5-attempt lockout (`423 Locked`), sliding-window rate limiting (`429`), strict CSP, and security audit logging.
- **Role-Based Access Control (RBAC) & Moderation** — `Student`, `Faculty`, and `Admin` roles with a live **Admin & Moderation Console** (platform analytics, SSE stream telemetry, SQLite migration status, content report queue, role management, and Verified Scholar badges).
- **Real Multipart File Uploads** — upload images (`PNG`, `JPG`, `WebP`, `GIF`) and `PDF` coursework artifacts up to **5 MB** with strict **extension + magic-byte signature validation**, served securely with `X-Content-Type-Options: nosniff`.
- **Email Verification & Password Reset** — optional SMTP delivery (`System.Net.Mail.SmtpClient`) with SHA-256 hashed 6-digit verification codes (30-min expiry) and 15-minute password reset tokens (with a safe dev outbox preview when SMTP is unset).
- **Academic Publishing Polish** — XSS-safe Markdown rendering (`##`, `**bold**`, `*italic*`, `` `code` ``, `> quotes`, lists, validated links), syntax-highlighted code blocks with line numbers & Copy, nested comment threads with **Like / Edit / Delete / Report**, and progressive **"Load More"** feed pagination backed by EF Core LINQ (`?page=&limit=`).

---

## System Architecture

```mermaid
flowchart LR
    subgraph Client["Zero-Dependency Vanilla Frontend (9 Views)"]
        UI["HTML5 / CSS3 Editorial Warm Dark"]
        JS["ES6+ Controllers & Reactive PubSub Store"]
        QR["Local QR SVG Generator (ISO 18004)"]
        MD["Safe Markdown Renderer"]
        SSE_C["EventSource SSE + BroadcastChannel"]
    end

    subgraph Edge["ASP.NET Core (.NET 10) Middleware Pipeline"]
        SEC["SecurityHeaders (CSP) & Static Allowlist"]
        RL["Per-IP Sliding-Window Rate Limiter"]
        JWT["HS256 JWT + Session Revocation Check"]
    end

    subgraph API["REST & Realtime Controllers"]
        AUTH["Auth + TOTP 2FA + Email Reset"]
        POSTS["Posts + Comments + Pagination"]
        CHAT["Chat + Typing + Read Receipts"]
        UPL["Uploads (Magic-Byte Verified)"]
        ADM["Admin RBAC + Moderation Queue"]
        EVT["Events SSE Hub (20s Keepalive)"]
    end

    subgraph Infra["Persistence & Delivery"]
        EF["EF Core 10 (CampusDbContext)"]
        DB[("SQLite WAL DB + /uploads Volume")]
        SMTP["Optional SMTP / Dev Outbox"]
    end

    UI --> JS
    JS --> QR
    JS --> MD
    JS <-->|"HTTPS / JSON / FormData"| SEC
    SSE_C <-->|"text/event-stream"| EVT
    SEC --> RL --> JWT --> API
    AUTH --> SMTP
    API --> EF --> DB
    UPL --> DB
    API --> EVT
```

---

## Normalized Relational Database Schema (ER Diagram)

Powered by **Entity Framework Core 10** (`backend/CampusConnect.Api/Data/CampusDbContext.cs`) running SQLite in **WAL mode** with foreign keys enforced and three tracked migrations:
- `001_InitialRelationalSchema`
- `002_RbacModerationAndUploads`
- `003_EmailVerificationAndReadReceipts`

```mermaid
erDiagram
    USERS ||--o{ POSTS : authors
    USERS ||--o{ COMMENTS : writes
    USERS ||--o{ POST_REACTIONS : reacts
    USERS ||--o{ COMMENT_REACTIONS : likes
    USERS ||--o{ FRIENDSHIPS : connects
    USERS ||--o{ FRIEND_REQUESTS : sends_receives
    USERS ||--o{ GROUP_MEMBERS : joins
    USERS ||--o{ CONVERSATION_PARTICIPANTS : participates
    USERS ||--o{ MESSAGES : sends
    USERS ||--o{ MARKETPLACE_ITEMS : sells
    USERS ||--o{ ORDERS : places
    USERS ||--o{ NOTIFICATIONS : receives
    USERS ||--o{ SESSIONS : owns
    USERS ||--o{ AUDIT_LOGS : triggers
    USERS ||--o{ UPLOADED_FILES : uploads

    POSTS ||--o{ COMMENTS : has
    POSTS ||--o{ POST_REACTIONS : receives
    COMMENTS ||--o{ COMMENTS : replies_to
    COMMENTS ||--o{ COMMENT_REACTIONS : receives
    GROUPS ||--o{ GROUP_MEMBERS : contains
    GROUPS ||--o{ POSTS : scopes
    CONVERSATIONS ||--o{ CONVERSATION_PARTICIPANTS : includes
    CONVERSATIONS ||--o{ MESSAGES : stores

    USERS {
        string Id PK
        string Email UK
        string StudentId
        string Role "Student | Faculty | Admin"
        bool IsVerifiedScholar
        bool EmailVerified
        bool TwoFactorEnabled
        int FailedLoginAttempts
    }
    POSTS {
        string Id PK
        string AuthorId FK
        string CourseCode
        string Title
        string Content
        string Media "image or pdf url"
        string CreatedAt
    }
    COMMENTS {
        string Id PK
        string PostId FK
        string AuthorId FK
        string ParentCommentId
        string Text
        string UpdatedAt
    }
    MESSAGES {
        string Id PK
        string ConversationId FK
        string SenderId FK
        string Text
        string ReadByJson
        string Timestamp
    }
    CONTENT_REPORTS {
        string Id PK
        string TargetType "post | comment"
        string TargetId
        string ReporterId
        string Reason
        string Status "pending | resolved | dismissed"
    }
    UPLOADED_FILES {
        string Id PK
        string UploaderId FK
        string ContentType
        long SizeBytes
        string Url
    }
```

---

## What's New in `v5.0.0`

| Feature | Highlights |
| --- | --- |
| **EF Core 10 + SQLite (WAL)** | Replaced flat-file JSON storage with normalized relational tables, foreign keys, indexes, migration ledger, auto-migration from legacy JSON, and server-side pagination (`GET /api/posts?page=1&limit=10`). |
| **Real File Uploads** | `POST /api/uploads` validates extension + magic-byte file headers (`PNG`, `JPG`, `JPEG`, `WebP`, `GIF`, `PDF`, 5 MB max) and serves files from `/uploads/` with `nosniff`. Wired into Feed Composer, Profile Avatar/Cover, and Marketplace listings. |
| **100% Live 2-User Chat** | Disabled fake auto-replies when connected to the backend. Added real-time SSE `chat:typing` indicators and persistent `chat:read` (`✓✓ Seen` / `✓ Sent`) receipts. |
| **RBAC + Admin Console** | Added `Student`, `Faculty`, and `Admin` roles, Verified Scholar badges, `POST /api/reports`, and a 3-tab **Admin & Moderation Console** (Analytics & SQLite Telemetry, Moderation Queue, Roles & Verification). |
| **Email Verification & Reset** | Added `EmailService` with optional SMTP env vars, 6-digit university email verification, and 15-minute SHA-256 hashed **Forgot / Reset Password** token flow right on `pages/auth.html`. |
| **Editorial Polish** | Safe Markdown renderer (`js/utils/markdown.js`), inline comment **Like / Edit / Delete / Report** actions with `(edited)` indicator, PDF artifact cards, and progressive **"Load More"** feed pagination. |
| **2FA QR Code + Live SSE** | Retained & integrated `v4.5.0` local ISO/IEC 18004 SVG QR code for Google Authenticator / Authy / Microsoft Authenticator and real-time in-place feed/comment/toast updates. |

---

## 9 Frontend Views

| View | Purpose |
| --- | --- |
| `index.html` | Coursework showcase feed, collapsible composer with Code + **Image/PDF Upload**, safe Markdown, **Load More** pagination, multi-reactions, bookmarks, nested comments (Like/Edit/Delete/Report), opportunities & sponsored widgets |
| `pages/auth.html` | Editorial Sign In / Sign Up gateway, PBKDF2/JWT auth, **TOTP 2FA challenge**, **Forgot/Reset Password modal**, & one-click demo profiles |
| `pages/profile.html` | Scholar profile with **Role & Verified badge**, Timeline, Project Showcases, About + **Skill Endorsements**, Cohort Peers, & **Avatar/Cover upload** |
| `pages/friends.html` | Peer directory search, department filters, friend requests queue, & live connection sync |
| `pages/chat.html` | Split-pane live messenger with SSE push, **live typing indicators**, and **read receipts (`✓✓ Seen`)** |
| `pages/groups.html` | Academic study cohorts, membership toggle, group creation, & group feed |
| `pages/marketplace.html` | Campus marketplace catalog with **real photo/PDF listing uploads**, category filters, & seller messaging |
| `pages/ads-manager.html` | Sponsored campaign KPIs, builder, budget tracking, & live placement preview |
| `pages/checkout.html` | Multi-method checkout, card preview, student wallet, receipts (`TXN-...`), & double-spend protection (`409 Conflict`) |

---

## 5-Minute Live Viva / Evaluation Demo Script

1. **Real-Time Multi-Tab Comments & Notifications**
   - Open the app in **Window A** (`harry@univ.edu` — Admin) and **Window B** (Incognito, `elena@univ.edu` — Faculty).
   - Notice the `.NET 10 · Live` indicator in the navbar.
   - In Window B, comment on Harry's Raft post and edit the comment → watch Window A update the comment count, open thread, `(edited)` tag, and toast notification **instantly without refreshing**.
2. **Real 2-User Chat with Typing & Read Receipts**
   - Open `pages/chat.html` in both windows on the Harry ↔ Elena conversation.
   - Start typing in Window B → Window A shows `"Elena Rostova is typing..."`.
   - Send a message → arrives immediately via SSE and flips from `✓ Sent` to `✓✓ Seen` once Window A views it.
3. **2FA Authenticator App QR Code**
   - Open `Me ▾ → Security & 2FA Center` → click **Set Up Authenticator App**.
   - Scan the locally rendered QR code with **Google Authenticator / Authy**, enter the 6-digit code, save the 6 single-use recovery codes, and sign in again to demonstrate the `202 Accepted` MFA challenge.
4. **Real Multipart Upload + Magic-Byte Security**
   - In the Feed Composer, click **↑ Upload Image / PDF** and attach a real PNG or PDF → renders inline immediately and persists in SQLite + `/uploads/`.
5. **RBAC Admin & Moderation Console**
   - As Elena (Faculty), open a post's `•••` menu → **Report Showcase**.
   - Switch to Harry (Admin) → `Me ▾ → Admin & Moderation` → inspect **Analytics & SQLite** (WAL mode, migration ledger, live SSE count), review & resolve the report in **Moderation Queue**, and toggle Verified Scholar status in **Roles & Verification**.
6. **Password Reset & Brute-Force Protection**
   - On `pages/auth.html`, click **Forgot?** to issue a 15-minute SHA-256 reset token and reset a password.
   - Attempt 5 wrong passwords on a demo user to trigger **`423 Locked`**, then inspect the **Security Audit Log**.

---

## Demo Accounts

All seeded accounts share the password **`Password123!`** (disable demo tokens in hardened production via `CAMPUS_ALLOW_DEMO_SESSION=false`).

| Name | Email | Student ID | Role | Verified | Major |
| --- | --- | --- | --- | :---: | --- |
| **Harry Thorne** | `harry@univ.edu` | `PU-2023-CS042` | **Admin** | ✅ | Computer Science |
| **Elena Rostova** | `elena@univ.edu` | `PU-2022-AI018` | **Faculty** | ✅ | Artificial Intelligence |
| **Marcus Vance** | `marcus@univ.edu` | `PU-2024-SE089` | Student | — | Software Engineering |
| **Priya Sharma** | `priya@univ.edu` | `PU-2023-BI031` | Student | — | Bioinformatics |
| **Liam Gallagher** | `liam@univ.edu` | `PU-2022-CY009` | Student | ✅ | Cybersecurity |

---

## Quickstart & Deployment

### Local Development (`.NET 10`)
```powershell
dotnet restore backend/CampusConnect.sln
dotnet build backend/CampusConnect.sln
dotnet run --project backend/CampusConnect.Api --urls http://localhost:5000
```
Open **http://localhost:5000** (API Explorer at **http://localhost:5000/api/docs**).

### Docker Container
```powershell
docker build -t campusconnect:v5 .
docker run -p 8080:8080 `
  -v campusconnect_data:/data `
  -e CAMPUS_DATA_DIR="/data" `
  -e CAMPUS_JWT_SECRET="replace-with-a-random-32-plus-character-secret-key" `
  -e CAMPUS_ALLOWED_ORIGINS="https://your-domain.example" `
  -e CAMPUS_ALLOW_DEMO_SESSION="false" `
  campusconnect:v5
```

### Environment Variables

| Variable | Description |
| --- | --- |
| `PORT` | HTTP bind port (`5000` locally, `8080` in Docker) |
| `CAMPUS_DATA_DIR` | Persistent directory for `campusconnect.sqlite` & `uploads/` (auto-detects `RAILWAY_VOLUME_MOUNT_PATH` / `RENDER_DISK_PATH`) |
| `CAMPUS_SQLITE_PATH` | Optional explicit path override for the SQLite database file |
| `CAMPUS_JWT_SECRET` | HS256 signing key (`>= 32` bytes; auto-generated & persisted if omitted in prod) |
| `CAMPUS_ALLOWED_ORIGINS` | Comma-separated allowed CORS origins |
| `CAMPUS_ALLOW_DEMO_SESSION` | Toggle demo token issuance (`true` in demo builds, set `false` for strict prod) |
| `SMTP_HOST` / `SMTP_PORT` / `SMTP_USER` / `SMTP_PASS` / `SMTP_FROM` | Optional SMTP credentials for real email verification & password resets |

### Cloud Hosting Notes
- **Primary (`railway.json`)**: Docker build on Railway with mounted `/data` volume (`campusconnect-data`) and `/api/health` healthcheck. *(Note: if Railway temporarily pauses free/trial deploys, use the backup blueprint below.)*
- **Backup (`render.yaml`)**: Ready-to-deploy Render Docker Web Service blueprint pointing at `./Dockerfile`.

---

## Automated Verification Suites

```powershell
# 1. Frontend & domain E2E test suite (164 tests, zero external deps)
node tests/e2e/test_runner.js

# 2. Live ASP.NET Core HTTP integration, security, SQLite, uploads, RBAC & email tests (32 tests)
node tests/backend_integration_test.js
```

---

## REST API Summary (`60+` Endpoints)

Explore interactively at **`GET /api/docs`** (or raw JSON at **`GET /api/docs?format=json`**).

| Domain | Key Endpoints |
| --- | --- |
| **System** | `GET /api/health` (includes SQLite WAL & migrations), `GET /api/bootstrap`, `GET /api/docs`, `POST /api/system/reset` |
| **Auth & Security** | `POST /api/auth/login`, `/register`, `/refresh`, `/logout`, `/logout-all`, `/2fa/setup`, `/2fa/enable`, `/2fa/disable`, `/verify-email/send`, `/verify-email/confirm`, `/forgot-password`, `/reset-password`, `GET /api/auth/sessions`, `GET /api/auth/audit-log` |
| **Posts & Comments** | `GET /api/posts?page=&limit=&userId=&category=&groupId=`, `POST/PUT/DELETE /api/posts/{id}`, `/reactions`, `/bookmark`, `/share`, `POST /api/posts/{id}/comments`, `PUT/DELETE /api/posts/{postId}/comments/{commentId}` |
| **Uploads** | `POST /api/uploads` (multipart, magic-byte checked, 5 MB max), `GET /api/uploads` |
| **Chat & Realtime** | `GET /api/events/stream`, `GET /api/events/status`, `GET/POST /api/chat/conversations`, `/messages`, `/typing`, `/read` |
| **RBAC & Moderation** | `POST /api/reports`, `GET /api/admin/analytics`, `GET /api/admin/reports`, `POST /api/admin/reports/{id}/resolve`, `PATCH /api/admin/users/{id}/role` |
| **Campus Ecosystem** | `/api/users`, `/api/friends`, `/api/groups`, `/api/marketplace`, `/api/orders`, `/api/ads`, `/api/notifications`, `/api/opportunities`, `/api/search` |
