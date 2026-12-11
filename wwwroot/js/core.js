/* js/core.js: kết nối server, trạng thái, act(), tiện ích giao diện. Tách từ index.html (tools/split_index.py). */
/* ============================================================
   KẾT NỐI SERVER (ASP.NET Core + SQLite)
   Toàn bộ luật chơi nằm ở server, trình duyệt chỉ hiển thị.
   ============================================================ */
const KEY = 'van-dao-player-id';
const Q = new URLSearchParams(location.search);
const MODE = Q.get('mode') || 'full';          // full | strip | panel
/** Tab đang ẩn (hoặc dải taskbar, không có bảng): khỏi vẽ, đỡ giật. Không đọc layout nên rẻ, gọi mỗi khung được. */
const paneOff = id => MODE === 'strip' || (MODE === 'full' && !document.body.classList.contains('book-open')) || !!document.getElementById('pane-' + id)?.hidden;
/** Giới hạn FPS vòng vẽ canvas (GPU tích hợp chạy 80%+ khi vẽ theo tần số màn hình): true khi đến lượt vẽ khung `key`. */
const FPS_SCENE = 30, FPS_FIGURE = 16, FPS_PANE = 30;   // nhân vật đứng: vẽ đúng nhịp sprite 16 FPS (main.js: mỗi lần sang khung mới), không lệch nhịp
const fpsLast = {};
function fpsGate(key, now, fps){
  const step = 1000 / fps, last = fpsLast[key];
  if (last != null && now - last < step - 2) return false;   // chừa 2ms cho rAF lệch nhịp
  fpsLast[key] = last != null && now - last < step * 2 ? last + step : now;   // giữ nhịp đều, bị trễ lâu thì đặt lại
  return true;
}
document.documentElement.classList.add(MODE);
document.body.classList.add(MODE);
if (MODE === 'panel') document.body.classList.add('book-fit');   // bảng vừa khít chiều cao (bản web: bật khi mở bảng phủ)
if (Q.get('opaque') === '1') document.body.classList.add('opaque');
// Gửi tin nhắn cho cửa sổ desktop (WebView2). Trên trình duyệt thường thì bỏ qua.
const notifyHost = (type, extra = {}) => { try { window.chrome?.webview?.postMessage({type, ...extra}); } catch(e){} };
// WebView2 nuốt chuột nên menu gốc của cửa sổ desktop không tự đóng khi bấm vào màn hình game: báo host đóng menu
if (window.chrome?.webview) document.addEventListener('pointerdown', () => notifyHost('menu-close'), true);
/** Nút "Thoát game" trên khung lỗi / màn hình chặn: chỉ có trong cửa sổ desktop (trình duyệt không tự đóng được). */
const quitButton = () => window.chrome?.webview ? '<button type="button" data-quit>Thoát game</button>' : '';
document.addEventListener('click', e => { if (e.target.closest('[data-quit]')) notifyHost('quit'); });
let DATA, ITEM = {}, S, recvAt = 0, busy = false;
// Đang giữ chuột/ngón tay: hoãn vẽ lại tự động (đồng bộ, nhận hàng Chợ). Vẽ lại giữa lúc nhấn và thả thay phần tử
// dưới con trỏ, trình duyệt không phát sự kiện click → bấm hụt (11/2026).
let pointerHeld = false;
addEventListener('pointerdown', () => { pointerHeld = true; }, true);
for (const ev of ['pointerup', 'pointercancel', 'blur']) addEventListener(ev, () => { pointerHeld = false; }, true);

/* map-sync:start */
/** Đồng bộ nhẹ (11/2026): danh sách ải theo mã nội dung (map.areasKey), giữ vài bản gần nhất để lấp vào khi server bỏ trống (map.areasOmitted). */
const MAP_AREAS = new Map();
/** Lấp danh sách ải cho trạng thái nhận về; trả false nếu server bỏ trống mà client không còn bản đó (cần đồng bộ đủ). */
function fillMapAreas(st){
  const m = st?.map; if (!m?.areasKey) return true;
  if (!m.areasOmitted){ MAP_AREAS.delete(m.areasKey); MAP_AREAS.set(m.areasKey, m.areas); while (MAP_AREAS.size > 4) MAP_AREAS.delete(MAP_AREAS.keys().next().value); return true; }
  const areas = MAP_AREAS.get(m.areasKey); if (!areas) return false;
  m.areas = areas; m.areasOmitted = false; return true;
}
/* map-sync:end */

let postSeq = 0;          // tăng mỗi lần gửi lệnh POST: sync() bỏ kết quả GET đã cũ (gửi trước lệnh) để không ghi đè trạng thái mới
async function api(method, url, body){
  if (method !== 'GET') postSeq++;
  const online=typeof onlineSession!=='undefined'&&onlineSession.enabled;
  const headers={'Content-Type':'application/json'};
  if(S?.map?.areasKey && MAP_AREAS.has(S.map.areasKey))headers['X-Map-Key']=S.map.areasKey;   // đồng bộ nhẹ: server không gửi lại danh sách ải nếu trùng mã
  if(online){
    if((onlineSession.session?.expires_at||0)*1000<Date.now()+30000)await onlineSession.refresh();
    headers.Authorization='Bearer '+onlineSession.session.access_token;
    if(method==='POST')headers['Idempotency-Key']=crypto.randomUUID();
  }
  const options={method,headers,body:method==='POST'?JSON.stringify(body ?? {}):undefined};
  let r;
  try{r=await fetch(url,options)}catch(error){if(!online)throw error;r=await fetch(url,options)}
  if(online&&r.status===401){await onlineSession.refresh();headers.Authorization='Bearer '+onlineSession.session.access_token;r=await fetch(url,options)}
  // máy chủ bận/đang khởi động: thử lại có giãn cách, cùng Idempotency-Key nên hành động không bị tính hai lần
  for(const wait of [500,1500]){if(!online||r.status!==503)break;await new Promise(done=>setTimeout(done,wait));r=await fetch(url,options)}
  const j = await r.json().catch(() => ({}));
  if (r.status === 426 && j.update) window.showUpdateGate?.(j.update);    // bản game đã cũ: server từ chối, hiện màn hình cập nhật
  if (!r.ok){ const e = new Error(j.error || 'Không kết nối được máy chủ.'); e.status = r.status; throw e; }
  return j;
}
const realm = () => DATA.realms[S.realm];
/** Trang phục đang mặc (S.skin, rỗng = theo cảnh giới) → bộ ảnh nhân vật: 'hero' (sprite chiến đấu) · 'heroStand' · 'heroMed' (ngồi thiền) · 'heroCast' (tung chiêu). */
/** Trang phục cần rương trang phục (unlockItem) chỉ dùng được khi đã mở rương đó (S.skinsUnlocked). */
const skinOpen = s => !s.unlockItem || (S?.skinsUnlocked || []).includes(s.id);
// trang phục mở bằng rương: mặc ngay, không cần cảnh giới (khớp GameService.SkinWearable)
const skinWearable = s => skinOpen(s) && (!!s.unlockItem || S.realm >= s.minRealm);
const skinGender = () => S?.gender || (DATA.skins?.find(x => x.id === S?.skin)?.gender) || 'male';
const autoSkin = () => skinGender() === 'female' ? (DATA.skins || []).filter(s => s.gender === 'female' && s.minRealm <= S.realm && skinWearable(s)).sort((a,b) => b.minRealm - a.minRealm)[0] || null : null;
const curSkin = () => (S && S.skin && DATA.skins?.find(x => x.id === S.skin && skinWearable(x))) || (S ? autoSkin() : null);
const skinArt = k => curSkin()?.[k] || realm()[k];
/** Chương có Boss rơi nguyên liệu đột phá item: " (chương N)" để ghi kèm tên Boss. */
const bossChapterFor = item => (DATA.chapters || []).find(x => x.bossItem === item || x.hardBossItem === item || x.nightmareBossItem === item || x.hell2BossItem === item);
const bossDifficultyFor = item => { const c = bossChapterFor(item); return c?.hell2BossItem === item ? 4 : c?.nightmareBossItem === item ? 2 : c?.hardBossItem === item ? 1 : 0; };
const BOSS_DIFF_TAG = {1:' · Khó', 2:' · Ác Mộng', 4:' · Địa Ngục 2'};
const bossChapterTag = item => { const c = bossChapterFor(item), d = bossDifficultyFor(item); return c ? ` · chương ${c.index + 1}${BOSS_DIFF_TAG[d] || ''}` : ''; };
/** Tên Boss rơi nguyên liệu item (Địa Ngục 2 có Boss riêng, khác Boss chương thường). */
const bossNameFor = item => { const c = bossChapterFor(item); return c?.hell2BossItem === item ? c.hell2Boss : c?.boss; };
/** Dòng gợi ý sau khi lên đại cảnh giới ri: Boss giữ nguyên liệu cho lần đột phá kế. */
/** 12/2026: hạch đột phá Thái Ất rơi từ Boss Thiên Giới (không thuộc chương nào), xem EndlessData.ThaiAtCoreFloor. */
const THAI_AT_CORE = 'thien_gioi_ngoc_linh_hach', THAI_AT_CORE_FLOOR = 30;
const bossChapterHint = ri => { const r = DATA.realms[ri], c = r && bossChapterFor(r.bossItem);
  if (r?.bossItem === THAI_AT_CORE) return `Đột phá kế cần ${ITEM[r.bossItem].name}: Boss Thiên Giới từ tầng ${THAI_AT_CORE_FLOOR}`;
  return c ? `Đột phá kế cần ${ITEM[r.bossItem].name}: Boss ${bossNameFor(r.bossItem)}${bossChapterTag(r.bossItem)}` : ''; };
// Tu vi dự đoán phía client giữa hai lần đồng bộ; server mới là nguồn chính xác
const qiNow = () => Math.min(S.qiReq, S.qi + S.rate * (performance.now() - recvAt) / 1000);
const exploreLeft = () => Math.max(0, S.exploreReadyInMs - (performance.now() - recvAt));
const hasAll = cost => cost.every(c => c.have >= c.need);
const fmtFull = n => Math.floor(n).toLocaleString('vi-VN');
// Floor compact values so an almost-full cultivation bar never rounds up to its target.
const fmtCompact = n => {
  const value = Math.floor(n), magnitude = Math.abs(value);
  const units = [[1e12, 'T'], [1e9, 'B'], [1e6, 'M'], [1e3, 'K']];
  const unit = units.find(([scale]) => magnitude >= scale);
  if (!unit || !Number.isFinite(value)) return fmtFull(value);
  const scaled = Math.trunc(value / (unit[0] / 100)) / 100;
  return scaled.toLocaleString('vi-VN', {maximumFractionDigits: 2}) + unit[1];
};
// Shared display formatter: preserve familiar values below one million.
const fmt = n => Math.abs(n) >= 1e6 ? fmtCompact(n) : fmtFull(n);
const fmtDecimal = n => Math.abs(n) >= 1e6 ? fmtCompact(n) : Number(n).toLocaleString('vi-VN', {maximumFractionDigits: 2});
// For plain display strings only, never HTML, IDs, form values or game calculations.
function fmtNumberText(text){
  return String(text).replace(/(^|[^\p{L}\p{N}_])([+-]?(?:\d{1,3}(?:\.\d{3})+(?:,\d+)?|\d{1,3}(?:,\d{3})+(?:\.\d+)?|\d+(?:[.,]\d+)?))(?![\p{L}\p{N}_])/gu, (_, prefix, token) => {
    const normalized = /\.\d{3}(?:\.|,|$)/.test(token) ? token.replace(/\./g, '').replace(',', '.')
      : /,\d{3}(?:,|\.|$)/.test(token) ? token.replace(/,/g, '') : token.replace(',', '.');
    const value = Number(normalized);
    return prefix + (Math.abs(value) >= 1e6 ? (token.startsWith('+') ? '+' : '') + fmtCompact(value) : token);
  });
}
function setQiDisplay(el, current, required){
  if (!el) return;
  el.textContent = `${fmtCompact(current)} / ${fmtCompact(required)}`;
  el.title = `${fmtFull(current)} / ${fmtFull(required)}`;
}
const $ = id => document.getElementById(id);

let lastPull = 0;
/** Hậu tố id rương theo mức độ khó của map (Thường · Khó · Ác mộng), khớp GameData.DiffChestSuffix. */
const DIFF_CHEST = ['', '_kho', '_ac_mong', '_dia_nguc_1', '_dia_nguc_2', '_vo_tan'];
const chestOf = (k, dif) => k + (DIFF_CHEST[dif || 0] || '');
/** Các loại rương, quý → thường, mỗi loại mức cao trước (thứ tự hiện trong thông báo nhận rương). */
const CHEST_IDS = ['ruong_boss', 'ruong_hiem', 'ruong_thuong'].flatMap(k => [5, 4, 3, 2, 1, 0].map(d => chestOf(k, d)));
let lastLogKey = '';
function setState(st){
  if (!fillMapAreas(st)){ MAP_AREAS.clear(); if (S?.map) S.map.areasKey = ''; sync(); return; }   // mất bản danh sách ải tương ứng: bỏ mã, xin lại trạng thái đủ
  const prevKey = lastLogKey, prev = S;
  S = st; recvAt = performance.now();
  if (typeof battleStageTravelUpdate === 'function') battleStageTravelUpdate(prev, S);
  // rương rơi từ quái: số rương trong túi tăng so với lần trước → thông báo
  if (prev && prev.id === S.id){
    const got = CHEST_IDS.map(k => [k, (S.inventory[k] || 0) - (prev.inventory?.[k] || 0)]).filter(([, n]) => n > 0);
    if (got.length && typeof showChestDrop === 'function') showChestDrop(got);
    const pm = prev.map, nm = S.map;
    if (pm && nm && pm.realm === nm.realm && pm.diff === nm.diff && pm.area <= (pm.normalAreaCount || DATA.areas) && nm.area < pm.area){
      const loss = (S.logs || []).find(l => /^Thua ở ải/.test(l.text));
      if (loss && Date.parse(loss.at) > mapPickAt) showKnockback(pm.area, nm.area);
    }
  }
  if (typeof kyDuyenNotice === 'function') kyDuyenNotice();   // kỳ duyên mới xuất hiện → toast + báo khay hệ thống
  const top = S.logs[0]; lastLogKey = top ? top.at + top.text : '';
  if (prevKey && top && lastLogKey !== prevKey && (top.kind === 'loot' || top.kind === 'gold') && typeof floats !== 'undefined'){
    const loot = (top.text.split(': ')[1] || '').replace(/\.$/, '').split(', ').filter(x => x.startsWith('+')).slice(0, 3);
    loot.forEach((txt, i) => floats.push({x:0, row:i, text:txt, t:-i*.15, c: i === 0 ? null : '#e9dfc4'}));
    if (top.kind === 'gold') rings.push({t:0, c:'#e6c46a', big:false});
  }
  renderAll();
  if (typeof renderStarterChoice === 'function') renderStarterChoice();
  if (typeof renderDailyLogin === 'function') renderDailyLogin();   // quà đăng nhập hằng ngày
  if (typeof renderNewbieQuest === 'function') renderNewbieQuest();   // nhiệm vụ tân thủ
  if (typeof renderBuffs === 'function') renderBuffs();   // hiệu lực đan hỗ trợ
  // Hành trang đầy: nhật ký mới kể từ lần trước (lần đầu mở game: chỉ dòng tổng kết lúc vắng mặt)
  if (typeof bagWatch === 'function'){
    const i = prevKey ? S.logs.findIndex(l => l.at + l.text === prevKey) : -1;
    bagWatch(prevKey ? S.logs.slice(0, i < 0 ? S.logs.length : i) : S.logs.slice(0, 3).filter(l => /^Vắng mặt/.test(l.text)));
  }
}
function localLog(text, kind){ S.logs.unshift({at:new Date().toISOString(), text, kind}); renderLog(); }

/* act-queue:start */
/** Hàng đợi lệnh (11/2026): bấm khi lệnh trước chưa xong thì xếp hàng chạy tiếp, không bỏ qua.
 *  Lệnh giống hệt đang chờ thì gộp (tránh dùng/mở hai lần do bấm đúp); đổi ải/chương/độ khó chỉ giữ lệnh mới nhất. */
const ACT_QUEUE_MAX = 5;
const isStageAct = path => /^(area|map|diff)\//.test(path);
function makeActQueue(run, onIdle){
  const waiting = [];
  let running = false;
  async function pump(){
    if (running) return;
    running = true;
    try {
      while (waiting.length){
        const job = waiting.shift();
        let ok = false;
        try { ok = await run(job.path); } catch(e){ ok = false; }
        job.done.forEach(resolve => resolve(ok));
      }
    } finally { running = false; if (onIdle) onIdle(); }
  }
  return {
    get busy(){ return running || waiting.length > 0; },
    get size(){ return waiting.length; },
    push(path){
      return new Promise(resolve => {
        const same = waiting.find(j => j.path === path) || (isStageAct(path) && waiting.find(j => isStageAct(j.path)));
        if (same){ same.path = path; same.done.push(resolve); }
        else if (waiting.length >= ACT_QUEUE_MAX){ resolve(false); return; }
        else waiting.push({path, done: [resolve]});
        pump();
      });
    }
  };
}
/* act-queue:end */
const actQueue = makeActQueue(actNow, () => { busy = false; live(); });
/* Phản hồi ngay (12/2026): lệnh đi về máy chủ mất ~0,5 giây. Nút vừa bấm sáng lên (act-pending) ngay lúc bấm,
 * tới khi lệnh của nó xong (vẽ lại giao diện thì nút mới thay nút cũ, tự hết trạng thái chờ). */
let actPressed = null, actPressedAt = 0;
if (typeof addEventListener === 'function'){   // test chạy core.js trong vm không có DOM
  addEventListener('pointerdown', e => { const b = e.target.closest?.('button,[role="button"]'); if (b){ actPressed = b; actPressedAt = performance.now(); } }, true);
  addEventListener('keydown', e => { if ((e.key === 'Enter' || e.key === ' ') && e.target.closest?.('button,[role="button"]')){ actPressed = e.target.closest('button,[role="button"]'); actPressedAt = performance.now(); } }, true);
}
function actPendingButton(){
  const b = actPressed;
  return b && b.isConnected && performance.now() - actPressedAt < 1500 ? b : null;
}
function act(path){
  busy = true;
  const b = actPendingButton();
  if (b){ b.classList.add('act-pending'); b.setAttribute('aria-busy', 'true'); }
  const job = actQueue.push(path);
  if (b) job.finally(() => { b.classList.remove('act-pending'); b.removeAttribute('aria-busy'); });
  return job;   // trả về true khi server đã nhận lệnh thành công
}
async function actNow(path){
  const prevRealm = S.realm;
  const changingStage = isStageAct(path);
  if (changingStage && typeof battleStageTravelStart === 'function'){
    battleStageTravelStart();
    notifyHost('stage-travel-start');
  }
  try {
    const res = await api('POST', `/api/players/${S.id}/${path}`);
    setState(res.state);
    // Đổi ải/chương/độ khó: server đã mở chuyến mới — bỏ ngay trận đang diễn (kể cả tuyệt kỹ đang chiếu dở) thay vì chờ diễn hết.
    if (changingStage && typeof battleVisualReset === 'function') battleVisualReset();
    notifyHost('changed');
    if (path === 'advance'){                     // hiệu ứng chạy sau khi lần vẽ lại của setState đã xong, tránh khựng khung đầu
      const k = res.kind || 'good';
      requestAnimationFrame(() => requestAnimationFrame(() => playBreak(k)));
      notifyHost('break', {kind: k});
    }
    if (res.craft) showCraft(res.craft);
    return true;
  } catch(e){ localLog(e.message, 'bad'); ddErr = {msg: e.message, at: performance.now()}; return false; }
  finally {
    if (changingStage && typeof battleStageTravelCancel === 'function' && battleStageTravelCancel())
      notifyHost('stage-travel-cancel');
    live();                               // busy tắt khi hàng đợi chạy hết (actQueue onIdle)
  }
}
async function channel(){
  // phản hồi ngay trên màn hình, server xác nhận sau
  const g = S.channelGain;
  // không dời recvAt: mốc này còn neo thám hiểm/buff/đột phá — chỉ bù S.qi để qiNow() ra đúng giá trị mới
  S.qi = Math.min(S.qiReq, qiNow() + g) - S.rate * (performance.now() - recvAt) / 1000;
  floats.push({x:(Math.random()-.5)*80, y:-170, text:'+' + fmt(g), t:0}); live();
  // seq: lệnh khác (bán, luyện…) gửi sau thì kết quả tu luyện này đã cũ, không ghi đè số linh thạch / hành trang mới
  try { const req = api('POST', `/api/players/${S.id}/channel`), seq = postSeq, res = await req; if (!busy && seq === postSeq) setState(res.state); notifyHost('changed'); }
  catch(e){ localLog(e.message, 'bad'); }
}
let lastSyncAt = 0;
const syncOnline = () => typeof onlineSession !== 'undefined' && onlineSession.enabled;
async function sync(){
  if (busy || !S || pointerHeld) return;   // giữ chuột: lần hẹn sau (main.js, 4 giây) đồng bộ lại
  lastSyncAt = performance.now();
  const seq = postSeq;
  try { const r = await api('GET', `/api/players/${S.id}`); if (!busy && !pointerHeld && seq === postSeq) setState(r.state ?? r); } catch(e){}
}

/* ============================================================
   GIAO DIỆN
   ============================================================ */
function icon(k){
  const it = ITEM[k], c = it.color;
  const ticketClass = k === 've_tai_xiu' ? ' ticket-premium ticket-gear' : k === 've_linh_thu' ? ' ticket-premium ticket-pet' : '';
  if (it.icon) return `<img class="ic${ticketClass}" src="${it.icon}" alt="" style="${it.tint ? `filter:${it.tint}` : ''}">`;
  const shapes = {
    stone:`<path d="M12 2.5 20 8.5 16.8 20.5H7.2L4 8.5Z" fill="${c}" opacity=".9"/><path d="M12 2.5 9.5 8.5 12 20.5 14.5 8.5Z M4 8.5H20" fill="none" stroke="#0e1416" stroke-opacity=".35" stroke-width="1"/>`,
    pill:`<circle cx="12" cy="12" r="8" fill="${c}"/><ellipse cx="9.3" cy="9" rx="3" ry="2" fill="#fff" opacity=".55"/>`,
    herb:`<path d="M12 21.5c0-3 .5-6 2-8.5" stroke="#5f8a52" stroke-width="1.6" fill="none"/><path d="M14 13c-5 1-9-2-10-8 6-1 10 2 10 8Z" fill="${c}"/><path d="M14 13c3-1 6-4 6-8-4 0-7 3-6 8Z" fill="${c}" opacity=".75"/>`,
    artifact:`<path d="M12 3c-3 0-5 2-5 5 0 2 1 3 2 4-2 1-3 3-3 5 0 2.5 2.7 4 6 4s6-1.5 6-4c0-2-1-4-3-5 1-1 2-2 2-4 0-3-2-5-5-5Z" fill="${c}"/><path d="M9 12h6" stroke="#0e1416" stroke-opacity=".4" stroke-width="1.4"/><circle cx="10" cy="7" r="1.4" fill="#fff" opacity=".5"/>`,
    quest:`<rect x="5" y="3" width="14" height="18" rx="2" fill="${c}"/><path d="M8 8h8M8 12h8M8 16h5" stroke="#0e1416" stroke-opacity=".45" stroke-width="1.4"/>`,
    core:`<circle cx="12" cy="12" r="10" fill="none" stroke="${c}" stroke-opacity=".5" stroke-width="1.4"/><circle cx="12" cy="12" r="6.5" fill="${c}"/><circle cx="10" cy="10" r="2" fill="#fff" opacity=".5"/>`,
    ore:`<path d="M12 2 21 12 12 22 3 12Z" fill="${c}"/><path d="M12 2 12 22 M3 12H21" stroke="#0e1416" stroke-opacity=".3"/>`,
  };
  return `<svg class="ic" viewBox="0 0 24 24" aria-hidden="true">${shapes[it.type]}</svg>`;
}

/* ---- Giữ nhịp hiệu ứng lặp khi vẽ lại DOM ----
   Các bảng (Hành trang, Lò ghép…) vẽ lại bằng innerHTML nên phần tử mới khiến animation lặp
   (viền đồ Đỏ, lấp lánh đồ Thiên…) chạy lại từ đầu → giật. Neo mọi animation vô hạn vào gốc
   document.timeline: phần tử mới tiếp tục đúng pha cũ (animation-delay âm vẫn giữ độ lệch). */
(function(){
  if (!document.getAnimations) return;
  let queued = false;
  const align = () => {
    queued = false;
    for (const a of document.getAnimations()){
      if (!(a instanceof CSSAnimation) || a.startTime === 0 || a.playState !== 'running') continue;
      if (a.effect?.getTiming().iterations !== Infinity) continue;
      a.startTime = 0;
    }
  };
  const kick = () => { if (!queued){ queued = true; requestAnimationFrame(align); } };
  new MutationObserver(kick).observe(document.documentElement, {childList:true, subtree:true, attributes:true, attributeFilter:['class']});
  addEventListener('DOMContentLoaded', kick); kick();
})();
