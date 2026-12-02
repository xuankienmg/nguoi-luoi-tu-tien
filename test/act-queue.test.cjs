// Hàng đợi lệnh: bấm khi lệnh trước chưa xong thì xếp hàng, không bỏ qua (core.js makeActQueue)
const {test} = require('node:test');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');
const source = fs.readFileSync('wwwroot/js/core.js', 'utf8');
const pure = source.slice(source.indexOf('/* act-queue:start */'), source.indexOf('/* act-queue:end */'));
const load = () => { const ctx = vm.createContext({}); vm.runInContext(pure + ';globalThis.Q={makeActQueue,ACT_QUEUE_MAX}', ctx); return ctx.Q; };

/** Server giả: mỗi lệnh chờ tới khi test gọi release(). */
function fakeServer(){
  const calls = [], gates = [];
  const run = path => new Promise(resolve => { calls.push(path); gates.push(resolve); });
  const release = async (ok = true) => { gates.shift()(ok); await new Promise(r => setImmediate(r)); };
  return {calls, run, release};
}

test('clicks while busy run in order instead of being dropped', async () => {
  const {makeActQueue} = load(), srv = fakeServer();
  let idle = 0;
  const q = makeActQueue(srv.run, () => idle++);
  const a = q.push('equip/kiem'), b = q.push('equip/giap');
  assert.equal(q.busy, true);
  assert.deepEqual(srv.calls, ['equip/kiem']);
  await srv.release();
  assert.deepEqual(srv.calls, ['equip/kiem', 'equip/giap']);
  await srv.release();
  assert.equal(await a, true);
  assert.equal(await b, true);
  assert.equal(q.busy, false);
  assert.equal(idle, 1);
});

test('identical waiting commands are merged (double click uses once)', async () => {
  const {makeActQueue} = load(), srv = fakeServer();
  const q = makeActQueue(srv.run);
  q.push('use/ruong_thuong');
  const w1 = q.push('use/ruong_hiem'), w2 = q.push('use/ruong_hiem');
  assert.equal(q.size, 1);
  await srv.release(); await srv.release();
  assert.deepEqual(srv.calls, ['use/ruong_thuong', 'use/ruong_hiem']);
  assert.equal(await w1, true);
  assert.equal(await w2, true);
});

test('stage changes keep only the latest waiting one', async () => {
  const {makeActQueue} = load(), srv = fakeServer();
  const q = makeActQueue(srv.run);
  q.push('equip/kiem');
  q.push('area/3'); q.push('map/2'); q.push('area/5');
  assert.equal(q.size, 1);
  await srv.release(); await srv.release();
  assert.deepEqual(srv.calls, ['equip/kiem', 'area/5']);
});

test('a failed command does not block the ones after it', async () => {
  const {makeActQueue} = load();
  const calls = [];
  const q = makeActQueue(async path => { calls.push(path); if (path === 'bad') throw new Error('x'); return true; });
  const bad = q.push('bad'), good = q.push('equip/kiem');
  assert.equal(await bad, false);
  assert.equal(await good, true);
  assert.deepEqual(calls, ['bad', 'equip/kiem']);
});

test('queue is capped; extra clicks resolve false', async () => {
  const {makeActQueue, ACT_QUEUE_MAX} = load(), srv = fakeServer();
  const q = makeActQueue(srv.run);
  q.push('running');
  for (let i = 0; i < ACT_QUEUE_MAX; i++) q.push('use/x' + i);
  assert.equal(await q.push('use/overflow'), false);
  assert.equal(q.size, ACT_QUEUE_MAX);
});
