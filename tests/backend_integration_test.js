/**
 * tests/backend_integration_test.js
 * End-to-end HTTP integration & security test suite for the ASP.NET Core (.NET 10)
 * backend and static frontend hosting on http://localhost:5000.
 */

const assert = require('assert');

const BASE_URL = process.env.CAMPUS_API_BASE_URL || 'http://localhost:5000';

let passed = 0;
let failed = 0;

async function runTest(name, fn) {
  try {
    await fn();
    passed++;
    console.log(`  ✓ [PASS] ${name}`);
  } catch (err) {
    failed++;
    console.error(`  ✗ [FAIL] ${name}: ${err.message}`);
  }
}

async function req(method, path, body = undefined, token = null, extraHeaders = {}) {
  const headers = { Accept: 'application/json', ...extraHeaders };
  if (token) headers.Authorization = `Bearer ${token}`;
  const opts = { method, headers };
  if (body !== undefined) {
    headers['Content-Type'] = 'application/json';
    opts.body = JSON.stringify(body);
  }
  const res = await fetch(`${BASE_URL}${path}`, opts);
  const text = await res.text();
  let json = null;
  try {
    json = JSON.parse(text);
  } catch (_) {}
  return { status: res.status, ok: res.ok, json, text, headers: res.headers };
}

async function main() {
  console.log(`\n=== CampusConnect ASP.NET Core Integration & Security Tests (${BASE_URL}) ===\n`);

  let harryToken = null;
  let elenaToken = null;
  let createdPostId = null;
  let createdCommentId = null;
  let createdRoomId = null;
  let createdGroupId = null;
  let createdItemId = null;
  let createdOrderTxn = null;
  let createdAdId = null;

  // Ensure clean starting seed state
  await req('POST', '/api/system/reset', {});

  await runTest('1. GET /api/health returns healthy with .NET version and security headers', async () => {
    const r = await req('GET', '/api/health');
    assert.strictEqual(r.status, 200);
    assert.strictEqual(r.json.status, 'healthy');
    assert.ok(r.json.framework && r.json.framework.includes('.NET'));
    assert.ok(r.json.counts.users >= 5);
    assert.strictEqual(r.headers.get('x-content-type-options'), 'nosniff');
    assert.strictEqual(r.headers.get('x-frame-options'), 'SAMEORIGIN');
    assert.ok((r.headers.get('cache-control') || '').includes('no-store'));
  });

  await runTest('2. Static frontend hosting serves allowed pages and blocks backend/tests/dotfiles', async () => {
    for (const p of ['/', '/pages/auth.html', '/pages/marketplace.html', '/pages/checkout.html', '/css/variables.css']) {
      const r = await fetch(`${BASE_URL}${p}`);
      assert.strictEqual(r.status, 200, `Expected 200 for ${p}, got ${r.status}`);
    }
    for (const blocked of [
      '/backend/CampusConnect.Api/appsettings.json',
      '/backend/CampusConnect.Api/App_Data/campusconnect.db.json',
      '/tests/backend_integration_test.js',
      '/.gitignore',
      '/README.md'
    ]) {
      const r = await fetch(`${BASE_URL}${blocked}`);
      assert.strictEqual(r.status, 404, `Expected 404 for sensitive path ${blocked}, got ${r.status}`);
    }
  });

  await runTest('3. GET /api/docs serves interactive HTML to browsers and JSON to API clients', async () => {
    const htmlRes = await req('GET', '/api/docs', undefined, null, { Accept: 'text/html' });
    assert.strictEqual(htmlRes.status, 200);
    assert.ok((htmlRes.headers.get('content-type') || '').includes('text/html'));
    assert.ok(htmlRes.text.includes('CampusConnect ASP.NET Core REST API'));

    const jsonRes = await req('GET', '/api/docs?format=json', undefined, null, { Accept: 'text/html' });
    assert.strictEqual(jsonRes.status, 200);
    assert.ok(Array.isArray(jsonRes.json.endpoints) && jsonRes.json.endpoints.length >= 40);
  });

  await runTest('4. GET /api/bootstrap exposes all 10 collections without leaking passwords', async () => {
    const r = await req('GET', '/api/bootstrap');
    assert.strictEqual(r.status, 200);
    for (const key of ['users', 'posts', 'comments', 'friendRequests', 'conversations', 'messages', 'groups', 'marketplace', 'adCampaigns', 'orders']) {
      assert.ok(Array.isArray(r.json[key]), `Missing array ${key}`);
    }
    r.json.users.forEach((u) => {
      assert.strictEqual(u.password, undefined, 'User DTO leaked password');
      assert.strictEqual(u.passwordHash, undefined, 'User DTO leaked passwordHash');
    });
  });

  await runTest('5. POST /api/auth/login rejects wrong password with 401', async () => {
    const r = await req('POST', '/api/auth/login', { identifier: 'harry@univ.edu', password: 'WrongPassword!' });
    assert.strictEqual(r.status, 401);
    assert.strictEqual(r.json.success, false);
  });

  await runTest('6. POST /api/auth/login authenticates harry@univ.edu & elena@univ.edu with HS256 JWTs', async () => {
    const r1 = await req('POST', '/api/auth/login', { identifier: 'harry@univ.edu', password: 'Password123!' });
    assert.strictEqual(r1.status, 200);
    assert.strictEqual(r1.json.user.id, 'u1');
    assert.ok(typeof r1.json.token === 'string' && r1.json.token.split('.').length === 3);
    harryToken = r1.json.token;

    const r2 = await req('POST', '/api/auth/login', { identifier: 'elena@univ.edu', password: 'Password123!' });
    assert.strictEqual(r2.status, 200);
    assert.strictEqual(r2.json.user.id, 'u2');
    elenaToken = r2.json.token;
  });

  await runTest('7. GET /api/auth/me enforces Bearer JWT authentication', async () => {
    const unauth = await req('GET', '/api/auth/me');
    assert.strictEqual(unauth.status, 401);

    const auth = await req('GET', '/api/auth/me', undefined, harryToken);
    assert.strictEqual(auth.status, 200);
    assert.strictEqual(auth.json.email, 'harry@univ.edu');
    assert.strictEqual(auth.json.passwordHash, undefined);
  });

  await runTest('8. POST /api/auth/register validates input, prevents duplicates, and supports change-password', async () => {
    const badEmail = await req('POST', '/api/auth/register', { name: 'Bad', email: 'not-an-email', password: 'Password123!' });
    assert.strictEqual(badEmail.status, 400);

    const email = `integration_${Date.now()}@univ.edu`;
    const r = await req('POST', '/api/auth/register', {
      name: 'Integration Tester',
      email,
      password: 'Password123!',
      major: 'Computer Science'
    });
    assert.strictEqual(r.status, 201);
    const newUserToken = r.json.token;

    const dup = await req('POST', '/api/auth/register', { name: 'Dup', email, password: 'Password123!' });
    assert.strictEqual(dup.status, 409);

    const wrongCur = await req('POST', '/api/auth/change-password', { currentPassword: 'Wrong', newPassword: 'NewPassword456!' }, newUserToken);
    assert.strictEqual(wrongCur.status, 401);

    const changed = await req('POST', '/api/auth/change-password', { currentPassword: 'Password123!', newPassword: 'NewPassword456!' }, newUserToken);
    assert.strictEqual(changed.status, 200);

    const relogin = await req('POST', '/api/auth/login', { identifier: email, password: 'NewPassword456!' });
    assert.strictEqual(relogin.status, 200);

    const search = await req('GET', '/api/users?q=Integration');
    assert.strictEqual(search.status, 200);
    assert.ok(search.json.some((u) => u.email === email));
  });

  await runTest('9. Authorization & anti-spoofing blocks cross-user mutations with 403 Forbidden', async () => {
    // Elena (u2) tries to act as Harry (u1)
    assert.strictEqual((await req('POST', '/api/posts', { authorId: 'u1', title: 'Spoof', content: 'Spoof' }, elenaToken)).status, 403);
    assert.strictEqual((await req('PUT', '/api/users/u1', { name: 'Hacked Name' }, elenaToken)).status, 403);
    assert.strictEqual((await req('DELETE', '/api/posts/p1', undefined, elenaToken)).status, 403);
    assert.strictEqual((await req('PATCH', '/api/marketplace/item1/status', { status: 'sold' }, elenaToken)).status, 403);
    assert.strictEqual((await req('GET', '/api/chat/conversations/room2/messages', undefined, elenaToken)).status, 403);
    assert.strictEqual((await req('POST', '/api/friends/requests/fr1/respond', { action: 'accept' }, elenaToken)).status, 403);
    assert.strictEqual((await req('GET', '/api/orders/ord-1001', undefined, elenaToken)).status, 403);
  });

  await runTest('10. Posts CRUD (create, edit, react, comment, comment react, share, comment delete, post delete)', async () => {
    const empty = await req('POST', '/api/posts', { title: '  ', content: '  ' }, harryToken);
    assert.strictEqual(empty.status, 400);

    const created = await req('POST', '/api/posts', {
      title: 'ASP.NET Core Integration Test Post',
      courseCode: 'CS501',
      content: 'Testing end-to-end persistence in .NET 10 Web API.'
    }, harryToken);
    assert.strictEqual(created.status, 201);
    createdPostId = created.json.id;

    const edited = await req('PUT', `/api/posts/${createdPostId}`, { title: 'Updated Post Title' }, harryToken);
    assert.strictEqual(edited.status, 200);
    assert.strictEqual(edited.json.title, 'Updated Post Title');

    const reacted = await req('POST', `/api/posts/${createdPostId}/reactions`, { reactionType: 'celebrate' }, harryToken);
    assert.strictEqual(reacted.status, 200);
    assert.ok(reacted.json.reactions.celebrate.includes('u1'));

    const c1 = await req('POST', `/api/posts/${createdPostId}/comments`, { text: 'Root review comment' }, harryToken);
    assert.strictEqual(c1.status, 201);
    createdCommentId = c1.json.id;

    const c2 = await req('POST', `/api/posts/${createdPostId}/comments`, { text: 'Nested reply', parentCommentId: createdCommentId }, harryToken);
    assert.strictEqual(c2.status, 201);
    assert.strictEqual(c2.json.parentId, createdCommentId);

    const cReact = await req('POST', `/api/posts/${createdPostId}/comments/${createdCommentId}/reactions`, {}, harryToken);
    assert.strictEqual(cReact.status, 200);
    assert.ok(cReact.json.reactions.like.includes('u1'));

    const cDel = await req('DELETE', `/api/posts/${createdPostId}/comments/${createdCommentId}`, undefined, harryToken);
    assert.strictEqual(cDel.status, 200);
    assert.strictEqual(cDel.json.removedCount, 2, 'Should delete root comment and its nested reply');

    const shared = await req('POST', `/api/posts/${createdPostId}/share`, { type: 'feed', quote: 'Great backend test!' }, harryToken);
    assert.strictEqual(shared.status, 200);
    assert.strictEqual(shared.json.post.sharesCount, 1);
    assert.ok(shared.json.newPost && shared.json.newPost.originalPost.id === createdPostId);

    const del = await req('DELETE', `/api/posts/${createdPostId}`, undefined, harryToken);
    assert.strictEqual(del.status, 200);
    assert.strictEqual(del.json.deleted, true);
  });

  await runTest('11. Chat conversation creation, message send, per-user unread tracking, and mark read', async () => {
    const room = await req('POST', '/api/chat/conversations', { targetUserId: 'u5' }, harryToken);
    assert.strictEqual(room.status, 200);
    createdRoomId = room.json.id;

    const msg = await req('POST', `/api/chat/conversations/${createdRoomId}/messages`, { text: 'Hello from integration test' }, harryToken);
    assert.strictEqual(msg.status, 201);

    const list = await req('GET', `/api/chat/conversations/${createdRoomId}/messages`, undefined, harryToken);
    assert.strictEqual(list.status, 200);
    assert.ok(list.json.some((m) => m.text === 'Hello from integration test'));

    // Harry's message increments unread count for Liam (u5), while remaining 0 for Harry (u1)
    const u5Rooms = await req('GET', '/api/chat/conversations?userId=u5');
    const u5Room = u5Rooms.json.find((c) => c.id === createdRoomId);
    assert.ok(u5Room && u5Room.unreadCount >= 1, 'Recipient unreadCount should increment');

    const read = await req('POST', `/api/chat/conversations/${createdRoomId}/read`, {}, harryToken);
    assert.strictEqual(read.status, 200);
    assert.strictEqual(read.json.unreadCount, 0);
  });

  await runTest('12. Groups create, update, membership toggle, postCount sync on delete, and group delete', async () => {
    const grp = await req('POST', '/api/groups', { name: 'DotNet Study Cohort', code: 'NET500', category: 'Academic' }, harryToken);
    assert.strictEqual(grp.status, 201);
    createdGroupId = grp.json.id;
    assert.ok(grp.json.members.includes('u1'));

    const upd = await req('PUT', `/api/groups/${createdGroupId}`, { description: 'Updated description' }, harryToken);
    assert.strictEqual(upd.status, 200);
    assert.strictEqual(upd.json.description, 'Updated description');

    const gp = await req('POST', '/api/posts', { title: 'Group Post', content: 'In group', groupId: createdGroupId }, harryToken);
    assert.strictEqual(gp.status, 201);
    assert.strictEqual((await req('GET', `/api/groups/${createdGroupId}`)).json.postCount, 1);

    await req('DELETE', `/api/posts/${gp.json.id}`, undefined, harryToken);
    assert.strictEqual((await req('GET', `/api/groups/${createdGroupId}`)).json.postCount, 0);

    const toggled = await req('POST', `/api/groups/${createdGroupId}/membership`, {}, harryToken);
    assert.strictEqual(toggled.status, 200);
    assert.ok(!toggled.json.members.includes('u1'));

    const delGrp = await req('DELETE', `/api/groups/${createdGroupId}`, undefined, harryToken);
    assert.strictEqual(delGrp.status, 200);
  });

  await runTest('13. Marketplace -> Checkout order -> sold state -> double-spend 409 & missing 404 guards', async () => {
    const item = await req('POST', '/api/marketplace', {
      title: 'ASP.NET Core in Action',
      category: 'Textbooks',
      price: 42.5,
      courseCode: 'WT301'
    }, harryToken);
    assert.strictEqual(item.status, 201);
    assert.strictEqual(item.json.isSold, false);
    createdItemId = item.json.id;

    const missing = await req('POST', '/api/orders', { itemId: 'does_not_exist' }, harryToken);
    assert.strictEqual(missing.status, 404);

    const order = await req('POST', '/api/orders', {
      itemId: createdItemId,
      paymentMethod: 'Student Wallet',
      deliveryType: 'Campus Pickup'
    }, harryToken);
    assert.strictEqual(order.status, 201);
    assert.ok(order.json.transactionId.startsWith('TXN-'));
    createdOrderTxn = order.json.transactionId;

    const receipt = await req('GET', `/api/orders/${createdOrderTxn}`, undefined, harryToken);
    assert.strictEqual(receipt.status, 200);
    assert.strictEqual(receipt.json.id, order.json.id);

    const doubleSpend = await req('POST', '/api/orders', {
      itemId: createdItemId,
      paymentMethod: 'Student Wallet'
    }, elenaToken);
    assert.strictEqual(doubleSpend.status, 409, 'Purchasing an already-sold item must return 409 Conflict');

    const after = await req('GET', `/api/marketplace/${createdItemId}`);
    assert.strictEqual(after.status, 200);
    assert.strictEqual(after.json.status, 'sold');
    assert.strictEqual(after.json.isSold, true);
  });

  await runTest('14. Ads create sanitizes javascript: XSS URIs, tracks active metrics, and pauses cleanly', async () => {
    const ad = await req('POST', '/api/ads', {
      title: 'DotNet Hackathon 2026',
      sponsorName: 'CS Dept',
      tagline: 'Build full-stack web apps.',
      ctaLink: 'javascript:alert(1)',
      budgetTotal: 200
    }, harryToken);
    assert.strictEqual(ad.status, 201);
    assert.strictEqual(ad.json.ctaLink, '#', 'Dangerous javascript: URI must be sanitized to #');
    createdAdId = ad.json.id;

    const imp = await req('POST', `/api/ads/${createdAdId}/impression`, {});
    assert.strictEqual(imp.status, 200);
    assert.strictEqual(imp.json.impressions, 1);

    const clk = await req('POST', `/api/ads/${createdAdId}/click`, {});
    assert.strictEqual(clk.status, 200);
    assert.strictEqual(clk.json.clicks, 1);
    assert.ok(clk.json.budgetSpent > 0);

    const paused = await req('PATCH', `/api/ads/${createdAdId}/status`, { status: 'paused' }, harryToken);
    assert.strictEqual(paused.status, 200);
    assert.strictEqual(paused.json.status, 'paused');

    const pausedClick = await req('POST', `/api/ads/${createdAdId}/click`, {});
    assert.strictEqual(pausedClick.json.clicks, 1, 'Paused ad should not accumulate clicks');
  });

  await runTest('15. Concurrent read/write stress test (25 parallel requests, zero 500 errors)', async () => {
    const jobs = [];
    for (let i = 0; i < 25; i++) {
      if (i % 4 === 0) jobs.push(req('GET', '/api/bootstrap'));
      else if (i % 4 === 1) jobs.push(req('GET', '/api/posts'));
      else if (i % 4 === 2) jobs.push(req('POST', '/api/posts/p1/reactions', { reactionType: 'like' }, harryToken));
      else jobs.push(req('POST', '/api/posts/p1/comments', { text: `Concurrent comment ${i}` }, harryToken));
    }
    const results = await Promise.all(jobs);
    results.forEach((r, idx) => {
      assert.ok(r.status >= 200 && r.status < 300, `Parallel request #${idx} returned HTTP ${r.status}: ${r.text}`);
    });
  });

  await runTest('16. Profile rename propagates to marketplace sellerName and rejects blank name', async () => {
    const upd = await req('PUT', '/api/users/u1', { name: 'Harry T. Renamed' }, harryToken);
    assert.strictEqual(upd.status, 200);
    const item = await req('GET', '/api/marketplace/item1');
    assert.strictEqual(item.json.sellerName, 'Harry T. Renamed');

    const blank = await req('PUT', '/api/users/u1', { name: '   ' }, harryToken);
    assert.strictEqual(blank.status, 200);
    assert.strictEqual(blank.json.name, 'Harry T. Renamed', 'Whitespace-only name must not blank existing name');
  });

  await runTest('17. POST /api/system/reset restores clean seed database', async () => {
    const r = await req('POST', '/api/system/reset', {});
    assert.strictEqual(r.status, 200);
    assert.strictEqual(r.json.users.length, 5);
    assert.strictEqual(r.json.posts.length, 8);
    assert.strictEqual(r.json.marketplace.length, 5);
    assert.strictEqual(r.json.comments.length, 14);
  });

  console.log(`\nIntegration Test Summary: ${passed} passed, ${failed} failed\n`);
  process.exit(failed > 0 ? 1 : 0);
}

main().catch((err) => {
  console.error('Fatal integration test error:', err);
  process.exit(1);
});
