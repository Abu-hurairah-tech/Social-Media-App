/**
 * tests/backend_integration_test.js
 * End-to-end HTTP integration test suite for the ASP.NET Core (.NET 10) backend
 * and static frontend hosting on http://localhost:5000.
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

async function req(method, path, body = undefined, token = null) {
  const headers = { Accept: 'application/json' };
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
  return { status: res.status, ok: res.ok, json, text };
}

async function main() {
  console.log(`\n=== CampusConnect ASP.NET Core Integration Tests (${BASE_URL}) ===\n`);

  let harryToken = null;
  let createdPostId = null;
  let createdCommentId = null;
  let createdRoomId = null;
  let createdGroupId = null;
  let createdItemId = null;
  let createdAdId = null;

  await runTest('1. GET /api/health returns healthy with .NET version and counts', async () => {
    const r = await req('GET', '/api/health');
    assert.strictEqual(r.status, 200);
    assert.strictEqual(r.json.status, 'healthy');
    assert.ok(r.json.framework && r.json.framework.includes('.NET'));
    assert.ok(r.json.counts.users >= 5);
  });

  await runTest('2. Static frontend hosting serves index.html and subpages', async () => {
    for (const p of ['/', '/pages/auth.html', '/pages/marketplace.html', '/pages/checkout.html', '/api/docs']) {
      const r = await fetch(`${BASE_URL}${p}`);
      assert.strictEqual(r.status, 200, `Expected 200 for ${p}, got ${r.status}`);
    }
  });

  await runTest('3. GET /api/bootstrap exposes all 10 collections without leaking passwords', async () => {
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

  await runTest('4. POST /api/auth/login rejects wrong password with 401', async () => {
    const r = await req('POST', '/api/auth/login', { identifier: 'harry@univ.edu', password: 'WrongPassword!' });
    assert.strictEqual(r.status, 401);
    assert.strictEqual(r.json.success, false);
  });

  await runTest('5. POST /api/auth/login authenticates harry@univ.edu and issues HS256 JWT', async () => {
    const r = await req('POST', '/api/auth/login', { identifier: 'harry@univ.edu', password: 'Password123!' });
    assert.strictEqual(r.status, 200);
    assert.strictEqual(r.json.success, true);
    assert.strictEqual(r.json.user.id, 'u1');
    assert.ok(typeof r.json.token === 'string' && r.json.token.split('.').length === 3);
    harryToken = r.json.token;
  });

  await runTest('6. GET /api/auth/me enforces Bearer JWT authentication', async () => {
    const unauth = await req('GET', '/api/auth/me');
    assert.strictEqual(unauth.status, 401);

    const auth = await req('GET', '/api/auth/me', undefined, harryToken);
    assert.strictEqual(auth.status, 200);
    assert.strictEqual(auth.json.email, 'harry@univ.edu');
    assert.strictEqual(auth.json.passwordHash, undefined);
  });

  await runTest('7. POST /api/auth/register creates new user and GET /api/users finds it', async () => {
    const email = `integration_${Date.now()}@univ.edu`;
    const r = await req('POST', '/api/auth/register', {
      name: 'Integration Tester',
      email,
      password: 'Password123!',
      major: 'Computer Science'
    });
    assert.strictEqual(r.status, 201);
    assert.strictEqual(r.json.success, true);
    assert.ok(r.json.token);

    const dup = await req('POST', '/api/auth/register', { name: 'Dup', email, password: 'Password123!' });
    assert.strictEqual(dup.status, 409);

    const search = await req('GET', '/api/users?q=Integration');
    assert.strictEqual(search.status, 200);
    assert.ok(search.json.some((u) => u.email === email));
  });

  await runTest('8. Posts CRUD, reactions, nested comments, share, and delete work', async () => {
    const created = await req('POST', '/api/posts', {
      title: 'ASP.NET Core Integration Test Post',
      courseCode: 'CS501',
      content: 'Testing end-to-end persistence in .NET 10 Web API.'
    }, harryToken);
    assert.strictEqual(created.status, 201);
    createdPostId = created.json.id;

    const reacted = await req('POST', `/api/posts/${createdPostId}/reactions`, { reactionType: 'celebrate' }, harryToken);
    assert.strictEqual(reacted.status, 200);
    assert.ok(reacted.json.reactions.celebrate.includes('u1'));

    const c1 = await req('POST', `/api/posts/${createdPostId}/comments`, { text: 'Root review comment' }, harryToken);
    assert.strictEqual(c1.status, 201);
    createdCommentId = c1.json.id;

    const c2 = await req('POST', `/api/posts/${createdPostId}/comments`, { text: 'Nested reply', parentCommentId: createdCommentId }, harryToken);
    assert.strictEqual(c2.status, 201);
    assert.strictEqual(c2.json.parentId, createdCommentId);

    const shared = await req('POST', `/api/posts/${createdPostId}/share`, { type: 'feed', quote: 'Great backend test!' }, harryToken);
    assert.strictEqual(shared.status, 200);
    assert.strictEqual(shared.json.post.sharesCount, 1);
    assert.ok(shared.json.newPost && shared.json.newPost.originalPost.id === createdPostId);

    const del = await req('DELETE', `/api/posts/${createdPostId}`, undefined, harryToken);
    assert.strictEqual(del.status, 200);
    assert.strictEqual(del.json.deleted, true);
  });

  await runTest('9. Chat conversation creation, message send, and mark read', async () => {
    const room = await req('POST', '/api/chat/conversations', { targetUserId: 'u5' }, harryToken);
    assert.strictEqual(room.status, 200);
    createdRoomId = room.json.id;

    const msg = await req('POST', `/api/chat/conversations/${createdRoomId}/messages`, { text: 'Hello from integration test' }, harryToken);
    assert.strictEqual(msg.status, 201);

    const list = await req('GET', `/api/chat/conversations/${createdRoomId}/messages`, undefined, harryToken);
    assert.strictEqual(list.status, 200);
    assert.ok(list.json.some((m) => m.text === 'Hello from integration test'));

    const read = await req('POST', `/api/chat/conversations/${createdRoomId}/read`, {}, harryToken);
    assert.strictEqual(read.status, 200);
    assert.strictEqual(read.json.unreadCount, 0);
  });

  await runTest('10. Groups create and toggle membership', async () => {
    const grp = await req('POST', '/api/groups', { name: 'DotNet Study Cohort', code: 'NET500', category: 'Academic' }, harryToken);
    assert.strictEqual(grp.status, 201);
    createdGroupId = grp.json.id;
    assert.ok(grp.json.members.includes('u1'));

    const toggled = await req('POST', `/api/groups/${createdGroupId}/membership`, {}, harryToken);
    assert.strictEqual(toggled.status, 200);
    assert.ok(!toggled.json.members.includes('u1'));
  });

  await runTest('11. Marketplace create -> Checkout order -> item marked sold', async () => {
    const item = await req('POST', '/api/marketplace', {
      title: 'ASP.NET Core in Action',
      category: 'Textbooks',
      price: 42.5,
      courseCode: 'WT301'
    }, harryToken);
    assert.strictEqual(item.status, 201);
    assert.strictEqual(item.json.isSold, false);
    createdItemId = item.json.id;

    const order = await req('POST', '/api/orders', {
      itemId: createdItemId,
      paymentMethod: 'Student Wallet',
      deliveryType: 'Campus Pickup'
    }, harryToken);
    assert.strictEqual(order.status, 201);
    assert.ok(order.json.transactionId.startsWith('TXN-'));

    const after = await req('GET', `/api/marketplace/${createdItemId}`);
    assert.strictEqual(after.status, 200);
    assert.strictEqual(after.json.status, 'sold');
    assert.strictEqual(after.json.isSold, true);
  });

  await runTest('12. Ads create, impression, and click spend tracking', async () => {
    const ad = await req('POST', '/api/ads', {
      title: 'DotNet Hackathon 2026',
      sponsorName: 'CS Dept',
      tagline: 'Build full-stack web apps.',
      budgetTotal: 200
    }, harryToken);
    assert.strictEqual(ad.status, 201);
    createdAdId = ad.json.id;

    const imp = await req('POST', `/api/ads/${createdAdId}/impression`, {});
    assert.strictEqual(imp.status, 200);
    assert.strictEqual(imp.json.impressions, 1);

    const clk = await req('POST', `/api/ads/${createdAdId}/click`, {});
    assert.strictEqual(clk.status, 200);
    assert.strictEqual(clk.json.clicks, 1);
    assert.ok(clk.json.budgetSpent > 0);
  });

  await runTest('13. POST /api/system/reset restores clean seed database', async () => {
    const r = await req('POST', '/api/system/reset', {});
    assert.strictEqual(r.status, 200);
    assert.strictEqual(r.json.users.length, 5);
    assert.strictEqual(r.json.posts.length, 8);
    assert.strictEqual(r.json.marketplace.length, 5);
  });

  console.log(`\nIntegration Test Summary: ${passed} passed, ${failed} failed\n`);
  process.exit(failed > 0 ? 1 : 0);
}

main().catch((err) => {
  console.error('Fatal integration test error:', err);
  process.exit(1);
});
