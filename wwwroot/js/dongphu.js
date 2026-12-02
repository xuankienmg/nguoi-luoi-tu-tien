/* js/dongphu.js: Tu luyện → Động Phủ. Linh Khoáng (sinh linh thạch mỗi giờ, nâng cấp bằng linh thạch) + Dược Viên (gieo linh thảo, chờ chín, thu hoạch).
   Server tính hết (GameService.DongPhu.cs); client chỉ cộng dồn kho khoáng / đếm ngược giữa hai lần đồng bộ. */
let dpSync = {now: 0, at: 0};
const dpSeed = {};   // luống → linh thảo đang chọn để gieo
/** Giờ máy chủ ước tính (ms): mốc server gửi + thời gian trôi trên máy khách. */
const dpNow = () => (S?.dongPhu?.now || Date.now()) + (Date.now() - dpSync.at);
const dpDur = ms => { const s = Math.max(0, Math.ceil(ms / 1000)), h = Math.floor(s / 3600), m = Math.floor(s % 3600 / 60);
  return h ? `${h} giờ ${m} phút` : m ? `${m} phút ${s % 60}s` : `${s}s`; };
/** Icon nét (SVG) cho Động Phủ. */
const DP_ICO = {
  mine: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 20 14 10"/><path d="M9 4c4-1 8 1 11 5-3-1-6-1-8 0"/><path d="M9 4c-1 2-1 4 0 6"/></svg>',
  garden: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 21v-9"/><path d="M12 12C12 8 9 5 4 5c0 4 3 7 8 7z"/><path d="M12 14c0-3 3-6 8-6 0 4-3 6-8 6z"/><path d="M5 21h14"/></svg>',
  rate: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="m4 16 5-5 4 4 7-7"/><path d="M15 8h5v5"/></svg>',
  store: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 8 12 4l8 4v10l-8 4-8-4z"/><path d="m4 8 8 4 8-4M12 12v10"/></svg>',
  cap: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 3 4 13h5v8h6v-8h5z"/></svg>',
  lock: '<svg viewBox="0 0 24 24" aria-hidden="true"><rect x="5" y="11" width="14" height="10" rx="2"/><path d="M8 11V8a4 4 0 0 1 8 0v3"/></svg>',
  collect: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 4v11M7 10l5 5 5-5"/><path d="M4 19h16"/></svg>',
  up: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 20V6M6 12l6-6 6 6"/><path d="M5 3h14"/></svg>',
  sickle: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M5 19 9 15"/><path d="M9 15c6 0 10-4 10-10-3 5-7 6-12 6"/></svg>',
  seed: '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M12 20c-4 0-6-3-6-6 0-4 6-10 6-10s6 6 6 10c0 3-2 6-6 6z"/><path d="M12 20v-7"/></svg>',
};
const DP_STONE = '<img class="dp-stone" src="img/stone/linh_thach.png" alt="" aria-hidden="true">';
const dpStored = d => d.mineLevel > 0 ? Math.min(d.cap, Math.floor(d.stored + d.rate * (dpNow() - d.now) / 3.6e6)) : 0;

/** Tab Động Phủ chỉ hiện khi đã mở (từ Trúc Cơ); chấm đỏ khi có luống chín hoặc kho khoáng đầy. */
function dongPhuTab(){
  const d = S?.dongPhu, tab = $('tab-dongphu'); if (!tab) return;
  if (d && d.now !== dpSync.now) dpSync = {now: d.now, at: Date.now()};
  tab.hidden = !d;
  const t = d ? dpNow() : 0;
  tab.classList.toggle('kd-dot', !!d && (d.plots.some(p => p.item && p.readyAt <= t) || (d.mineLevel > 0 && dpStored(d) >= d.cap)));
}

function renderDongPhu(){
  const pane = $('pane-dongphu'); if (!pane) return;
  dongPhuTab();
  const d = S?.dongPhu;
  if (!d){ pane.innerHTML = '<p class="dp-lock">Đạt Trúc Cơ để mở Động Phủ.</p>'; return; }
  const stones = S.inventory?.linh_thach || 0, t = dpNow();
  const lv = d.mineLevel, maxed = lv >= d.mineMaxLevel, capped = lv >= d.mineLevelCap;
  const upLabel = lv === 0 ? 'Khai mở Linh Khoáng' : maxed ? 'Đã tối đa' : capped ? 'Cần đột phá' : `Nâng cấp ${lv + 1}`;
  const upTip = maxed ? '' : capped ? `Cảnh giới hiện tại cho phép tối đa cấp ${d.mineLevelCap}` : `Tốn ${fmt(d.upgradeCost)} linh thạch`;
  const stored = dpStored(d);
  const seeds = d.seeds || [];
  const firstLocked = d.plots.find(p => p.locked)?.index;
  const plots = d.plots.map(p => {
    if (p.locked){
      const realmOk = S.realm >= p.needRealm, next = p.index === firstLocked;
      const why = !realmOk ? `Đạt ${p.needRealmName} để mở` : !next ? 'Mở các luống trước trước' : `Tốn ${fmt(p.unlockCost)} linh thạch`;
      return `<li class="dp-plot locked"><span class="dp-soil dp-lockbox">${DP_ICO.lock}</span>
        <span class="dp-info"><small>Luống ${p.index + 1}</small><b>Chưa mở khóa</b><em>${why}</em></span>
        ${next && realmOk ? `<button type="button" class="dp-btn" data-dp-unlock ${busy || stones < p.unlockCost ? 'disabled' : ''}><span class="dp-bl">${DP_ICO.lock}Mở khóa</span><small>${DP_STONE}${fmt(p.unlockCost)}</small></button>` : ''}</li>`;
    }
    if (!p.item){
      const sel = dpSeed[p.index] && seeds.some(s => s.item === dpSeed[p.index]) ? dpSeed[p.index] : seeds[seeds.length - 1]?.item;
      const s = seeds.find(x => x.item === sel);
      return `<li class="dp-plot empty"><span class="dp-soil" aria-hidden="true"></span>
        <label><small>Luống ${p.index + 1} · trống</small><select data-dp-seed="${p.index}">${seeds.map(x => `<option value="${x.item}" ${x.item === sel ? 'selected' : ''}>${ITEM[x.item]?.name || x.item} · ${dpDur(x.seconds * 1000)}</option>`).join('')}</select></label>
        <button type="button" class="dp-btn" data-dp-plant="${p.index}" ${busy || !s || stones < s.cost ? 'disabled' : ''}><span class="dp-bl">${DP_ICO.seed}Gieo</span><small>${DP_STONE}${s ? fmt(s.cost) : 0}</small></button></li>`;
    }
    const ready = p.readyAt <= t, pct = Math.min(100, (t - p.plantedAt) / Math.max(1, p.readyAt - p.plantedAt) * 100);
    return `<li class="dp-plot ${ready ? 'ready' : 'grow'}"><span class="dp-herb">${itemImg(p.item)}</span>
      <span class="dp-info"><small>Luống ${p.index + 1}</small><b>${ITEM[p.item]?.name || p.item}</b>
        <span class="ev-bar dp-bar"><i data-dp-bar="${p.index}" style="width:${pct}%"></i></span>
        <em data-dp-left="${p.index}">${ready ? 'Đã chín' : 'Còn ' + dpDur(p.readyAt - t)}</em></span>
      <button type="button" class="dp-btn gold" data-dp-harvest="${p.index}" ${busy || !ready ? 'disabled' : ''}><span class="dp-bl">${DP_ICO.sickle}Thu hoạch</span></button></li>`;
  }).join('');
  const anyReady = d.plots.some(p => p.item && p.readyAt <= t);
  pane.innerHTML = `<div class="dp">
    <section class="dp-card dp-mine" aria-label="Linh Khoáng">
      <header><span class="dp-badge">${DP_ICO.mine}</span><div class="dp-head"><small>Động Phủ · Linh Khoáng</small><h3>${lv ? `Cấp ${lv}` : 'Chưa khai mở'}</h3></div><img class="dp-ico" src="img/stone/linh_thach.png" alt=""></header>
      <div class="dp-rows">
        <div><span>${DP_ICO.rate}Sản lượng</span><b>${fmt(d.rate)} / giờ${!maxed ? ` <small>→ ${fmt(d.nextRate)}</small>` : ''}</b></div>
        <div><span>${DP_ICO.store}Kho khoáng</span><b><span data-dp-stored>${fmt(stored)}</span> / ${fmt(d.cap)}</b></div>
        <div><span>${DP_ICO.cap}Giới hạn cấp</span><b>${d.mineLevelCap} / ${d.mineMaxLevel}</b></div>
      </div>
      <span class="ev-bar dp-bar"><i data-dp-mbar style="width:${d.cap ? stored / d.cap * 100 : 0}%"></i></span>
      <p class="dp-sub">Kho chứa tối đa 12 giờ sản lượng, đầy thì ngừng sinh. Giới hạn cấp tăng theo cảnh giới.</p>
      <div class="dp-acts">
        <button type="button" class="dp-btn gold" data-dp-collect ${busy || !lv || stored < 1 ? 'disabled' : ''}><span class="dp-bl">${DP_ICO.collect}Thu linh thạch</span></button>
        <button type="button" class="dp-btn" data-dp-up ${busy || maxed || capped || stones < d.upgradeCost ? 'disabled' : ''} ${upTip ? `data-tip="${upTip}"` : ''}><span class="dp-bl">${DP_ICO.up}${upLabel}</span>${!maxed && !capped ? `<small>${DP_STONE}${fmt(d.upgradeCost)}</small>` : ''}</button>
      </div>
    </section>
    <section class="dp-card dp-garden" aria-label="Dược Viên">
      <header><span class="dp-badge">${DP_ICO.garden}</span><div class="dp-head"><small>Động Phủ · Dược Viên</small><h3>${d.plots.filter(p => !p.locked).length} / ${d.plots.length} luống</h3></div>
        <button type="button" class="dp-btn gold" data-dp-harvest="-1" ${busy || !anyReady ? 'disabled' : ''}><span class="dp-bl">${DP_ICO.sickle}Thu hoạch tất cả</span></button></header>
      <ol class="dp-plots">${plots}</ol>
      <p class="dp-sub">Mỗi luống cho ${seeds[0]?.qty || 3} cây. Mở khóa thêm luống bằng linh thạch (luống 4 cần Nguyên Anh, luống 5 cần Hợp Thể); linh thảo mới mở theo cảnh giới.</p>
    </section></div>`;
}

/** Cập nhật số đếm mỗi giây (không vẽ lại cả bảng để giữ ô chọn giống). */
setInterval(() => {
  const d = S?.dongPhu; if (!d) return;
  dongPhuTab();
  if (paneOff('dongphu')) return;
  const t = dpNow(), st = dpStored(d);
  const el = document.querySelector('[data-dp-stored]'); if (el) el.textContent = fmt(st);
  const mb = document.querySelector('[data-dp-mbar]'); if (mb) mb.style.width = (d.cap ? st / d.cap * 100 : 0) + '%';
  let flip = false;
  for (const p of d.plots){
    if (!p.item) continue;
    const left = document.querySelector(`[data-dp-left="${p.index}"]`), bar = document.querySelector(`[data-dp-bar="${p.index}"]`);
    if (bar) bar.style.width = Math.min(100, (t - p.plantedAt) / Math.max(1, p.readyAt - p.plantedAt) * 100) + '%';
    if (left){ const ready = p.readyAt <= t; if (ready && left.textContent !== 'Đã chín') flip = true; left.textContent = ready ? 'Đã chín' : 'Còn ' + dpDur(p.readyAt - t); }
  }
  const col = document.querySelector('[data-dp-collect]'); if (col && !busy && d.mineLevel && st >= 1) col.disabled = false;
  if (flip) renderDongPhu();   // vừa chín: bật nút Thu hoạch
}, 1000);

$('pane-dongphu')?.addEventListener('change', e => {
  const s = e.target.closest('[data-dp-seed]'); if (!s) return;
  dpSeed[s.dataset.dpSeed] = s.value; renderDongPhu();
});
$('pane-dongphu')?.addEventListener('click', async e => {
  const b = e.target.closest('button'); if (!b || b.disabled) return;
  let path = '';
  if (b.dataset.dpUp !== undefined) path = 'dongphu/mine/upgrade';
  else if (b.dataset.dpUnlock !== undefined) path = 'dongphu/plot/unlock';
  else if (b.dataset.dpCollect !== undefined) path = 'dongphu/mine/collect';
  else if (b.dataset.dpHarvest !== undefined) path = `dongphu/harvest?i=${b.dataset.dpHarvest}`;
  else if (b.dataset.dpPlant !== undefined){
    const i = +b.dataset.dpPlant, item = pane$seed(i); if (!item) return;
    path = `dongphu/plant?i=${i}&item=${encodeURIComponent(item)}`;
  }
  if (!path) return;
  await act(path); renderDongPhu();
});
/** Giống đang chọn ở luống i (đọc từ ô chọn trên bảng). */
const pane$seed = i => document.querySelector(`[data-dp-seed="${i}"]`)?.value || dpSeed[i];
