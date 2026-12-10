const {test} = require('node:test');
const assert = require('node:assert/strict');
const vm = require('node:vm');
const fs = require('node:fs');

test('each envelope opening displays its exact payout and restarts the toast', () => {
  const toast = {classList: {remove() {}, toggle() {}}, hidden: true};
  const context = vm.createContext({
    $: () => toast, ITEM: {linh_thach: {name: 'Linh thạch'}, li_xi_giang_sinh: {name: 'Lì xì Giáng Sinh'}},
    itemImg: () => '', fmt: String, craftTimer: 0, clearTimeout() {}, setTimeout: () => 1
  });
  vm.runInContext(fs.readFileSync('wwwroot/js/notify.js', 'utf8'), context);
  for (const qty of [1_000_000, 37_456_789, 100_000_000]) {
    context.showCraft({recipe: 'chest:li_xi', output: {item: 'linh_thach', qty}, inputs: [{item: 'li_xi_giang_sinh', qty: 1}]});
    assert.match(toast.innerHTML, /Mở lì xì Giáng Sinh/);
    assert.ok(toast.innerHTML.includes(qty.toLocaleString('vi-VN')));
    assert.equal(toast.hidden, false);
  }
});

function setup(now = Date.parse('2026-12-20T12:00:00+07:00')) {
  const nav = {dataset: {}}, body = {dataset: {}, classList: {toggle() {}}};
  const calls = [], timers = [];
  let click;
  const pane = {
    querySelector: s => s === '.ev-list' ? nav : s === '.ev-body' ? body : {},
    addEventListener(type, handler) { click = handler; }
  };
  const ev = {active: true, endsAt: now + 3600000, earned: 20, hung: 0,
    milestones: [3,5,10].map(points => ({points, claimed: false, rewards: []}))};
  const context = vm.createContext({
    Date: class extends Date { static now() { return now; } },
    S: {christmas: ev, inventory: {}, dailyQuest: {points: 0, maxPoints: 100, weekPoints: 0}},
    window: {}, document: {querySelector() {}}, PANE_RENDER: {}, paneDirty: new Set(), fmt: String, busy: false,
    $: id => id === 'pane-event' ? pane : null, act: async path => { calls.push(path); }, sync: () => calls.push('sync'),
    setInterval(fn, delay) { if (delay === 1000) timers.push(fn); }
  });
  vm.runInContext(fs.readFileSync('wwwroot/js/events.js','utf8'),context);
  context.window.selectEvent('christmas');
  const render = () => context.PANE_RENDER.event();
  render();
  return {ev, nav, body, calls, render, timers, context, click: dataset => click({target: {
    closest: selector => selector === 'button' ? {dataset} : null
  }})};
}

test('tree changes at each milestone and distinguishes held ornaments from hung ornaments', () => {
  const {ev, nav, body, render} = setup();
  for (const [hung, stage] of [[0,0],[2,0],[3,1],[4,1],[5,2],[9,2],[10,3],[15,3]]) {
    ev.hung = hung;
    render();
    assert.match(body.innerHTML, new RegExp('xm-stage-' + stage));
    assert.match(body.innerHTML, new RegExp((20 - hung) + ' quả châu trong tay'));
    assert.equal(body.innerHTML.includes('class="xm-present"'), stage >= 2);
    assert.equal(body.innerHTML.includes('class="xm-star"'), stage >= 3);
    assert.equal(nav.innerHTML.includes('class="ev-badge"'), stage > 0);
  }
  ev.milestones.forEach(m => m.claimed = true);
  render();
  assert.doesNotMatch(nav.innerHTML,/class="ev-badge"/);
  assert.match(body.innerHTML,/Đã nhận quà/);
});

test('panel routes hang and claim to game actions and points empty hands to daily quests', async () => {
  const {ev, body, calls, render, click} = setup();
  await click({xmHang: ''});
  ev.hung = ev.earned;
  render();
  assert.match(body.innerHTML,/data-ev-sel="quest"/);
  await click({xmClaim: '1'});
  assert.deepEqual(calls,['christmas/hang','christmas/claim?i=1']);
});

test('snowflake milestones have their own progress and claim route', async () => {
  const {ev, body, calls, render, click} = setup();
  ev.snowflakes = 3;
  ev.snowMilestones = ev.milestones.map(m => ({...m}));
  render();
  assert.match(body.innerHTML, /xm-snow-count">❄ 3 Bông Tuyết đã thu thập/);
  assert.match(body.innerHTML, /data-xm-claim="0" data-xm-snow\s*>Nhận quà/);
  await click({xmClaim: '0', xmSnow: ''});
  assert.deepEqual(calls, ['christmas/claim?i=0&snow=true']);
  ev.snowflakes = 0;
  ev.adminCanClaim = true;
  render();
  assert.match(body.innerHTML, /data-xm-claim="0" data-xm-snow disabled>Còn 3 Bông Tuyết/);
});

test('expiry closes open panel, clears badge and synchronizes once', async () => {
  const {ev, body, nav, calls, click, timers, context, render} = setup();
  ev.endsAt = 1;
  timers[0]();
  timers[0]();
  await click({xmClaim: '0'});
  assert.deepEqual(calls,['sync']);
  assert.match(body.innerHTML,/đã khép lại/);
  assert.doesNotMatch(body.innerHTML,/data-xm-/);
  context.window.selectEvent('login');
  render();
  assert.doesNotMatch(nav.innerHTML,/data-ev-sel="christmas"/);
});

test('opening day shows the active event and hang action', () => {
  const {nav, body} = setup(Date.parse('2026-12-09T00:00:00+07:00'));
  assert.match(nav.innerHTML, /data-ev-sel="christmas"/);
  assert.match(body.innerHTML, /data-xm-hang/);
});
