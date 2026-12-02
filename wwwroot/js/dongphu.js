/* js/dongphu.js: Tu luyện → Động Phủ. Linh Khoáng (sinh linh thạch mỗi giờ, nâng cấp bằng linh thạch) + Dược Viên (gieo linh thảo, chờ chín, thu hoạch).
   Server tính hết (GameService.DongPhu.cs); client chỉ cộng dồn kho khoáng / đếm ngược giữa hai lần đồng bộ. */
let dpSync = {now: 0, at: 0};
const dpSeed = {};   // luống → linh thảo đang chọn để gieo
/** Giờ máy chủ ước tính (ms): mốc server gửi + thời gian trôi trên máy khách. */
const dpNow = () => (S?.dongPhu?.now || Date.now()) + (Date.now() - dpSync.at);
const dpDur = ms => { const s = Math.max(0, Math.ceil(ms / 1000)), h = Math.floor(s / 3600), m = Math.floor(s % 3600 / 60);
  return h ? `${h} giờ ${m} phút` : m ? `${m} phút ${s % 60}s` : `${s}s`; };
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
  const plots = d.plots.map(p => {
    if (!p.item){
      const sel = dpSeed[p.index] && seeds.some(s => s.item === dpSeed[p.index]) ? dpSeed[p.index] : seeds[seeds.length - 1]?.item;
      const s = seeds.find(x => x.item === sel);
      return `<li class="dp-plot empty"><span class="dp-soil" aria-hidden="true"></span>
        <label><small>Luống ${p.index + 1} · trống</small><select data-dp-seed="${p.index}">${seeds.map(x => `<option value="${x.item}" ${x.item === sel ? 'selected' : ''}>${ITEM[x.item]?.name || x.item} · ${dpDur(x.seconds * 1000)}</option>`).join('')}</select></label>
        <button type="button" class="dp-btn" data-dp-plant="${p.index}" ${busy || !s || stones < s.cost ? 'disabled' : ''}>Gieo · ${s ? fmt(s.cost) : 0}</button></li>`;
    }
    const ready = p.readyAt <= t, pct = Math.min(100, (t - p.plantedAt) / Math.max(1, p.readyAt - p.plantedAt) * 100);
    return `<li class="dp-plot ${ready ? 'ready' : 'grow'}"><span class="dp-herb">${itemImg(p.item)}</span>
      <span class="dp-info"><small>Luống ${p.index + 1}</small><b>${ITEM[p.item]?.name || p.item}</b>
        <span class="ev-bar dp-bar"><i data-dp-bar="${p.index}" style="width:${pct}%"></i></span>
        <em data-dp-left="${p.index}">${ready ? 'Đã chín' : 'Còn ' + dpDur(p.readyAt - t)}</em></span>
      <button type="button" class="dp-btn gold" data-dp-harvest="${p.index}" ${busy || !ready ? 'disabled' : ''}>Thu hoạch</button></li>`;
  }).join('');
  const anyReady = d.plots.some(p => p.item && p.readyAt <= t);
  pane.innerHTML = `<div class="dp">
    <section class="dp-card dp-mine" aria-label="Linh Khoáng">
      <header><div><small>Động Phủ · Linh Khoáng</small><h3>${lv ? `Cấp ${lv}` : 'Chưa khai mở'}</h3></div><img class="dp-ico" src="img/stone/linh_thach.png" alt=""></header>
      <div class="dp-rows">
        <div><span>Sản lượng</span><b>${fmt(d.rate)} / giờ${!maxed ? ` <small>→ ${fmt(d.nextRate)}</small>` : ''}</b></div>
        <div><span>Kho khoáng</span><b><span data-dp-stored>${fmt(stored)}</span> / ${fmt(d.cap)}</b></div>
      </div>
      <span class="ev-bar dp-bar"><i data-dp-mbar style="width:${d.cap ? stored / d.cap * 100 : 0}%"></i></span>
      <p class="dp-sub">Kho chứa tối đa 12 giờ sản lượng, đầy thì ngừng sinh. Giới hạn cấp theo cảnh giới: ${d.mineLevelCap}/${d.mineMaxLevel}.</p>
      <div class="dp-acts">
        <button type="button" class="dp-btn gold" data-dp-collect ${busy || !lv || stored < 1 ? 'disabled' : ''}>Thu linh thạch</button>
        <button type="button" class="dp-btn" data-dp-up ${busy || maxed || capped || stones < d.upgradeCost ? 'disabled' : ''} ${upTip ? `data-tip="${upTip}"` : ''}>${upLabel}${!maxed && !capped ? `<small>${fmt(d.upgradeCost)} linh thạch</small>` : ''}</button>
      </div>
    </section>
    <section class="dp-card dp-garden" aria-label="Dược Viên">
      <header><div><small>Động Phủ · Dược Viên</small><h3>${d.plots.length} luống</h3></div>
        <button type="button" class="dp-btn gold" data-dp-harvest="-1" ${busy || !anyReady ? 'disabled' : ''}>Thu hoạch tất cả</button></header>
      <ol class="dp-plots">${plots}</ol>
      <p class="dp-sub">Mỗi luống cho ${seeds[0]?.qty || 3} cây. Mở thêm luống ở Nguyên Anh và Hợp Thể; linh thảo mới mở theo cảnh giới.</p>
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
