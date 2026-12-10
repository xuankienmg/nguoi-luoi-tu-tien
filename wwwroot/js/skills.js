/* js/skills.js: tab Công pháp + xem trước chiêu Hỏa/Thủy. Tách từ index.html (tools/split_index.py). */
// =====================================================================
// CÔNG PHÁP: cây kỹ năng theo hệ. Khung dùng chung cho mọi hệ — cây vẽ hoàn toàn từ dữ liệu
// (DATA.skillTree: hàng/cột trên lưới 7×5 + kỹ năng tiền đề), thêm hệ mới chỉ cần thêm dữ liệu ở server.
// =====================================================================
// ---- Hỏa Cầu: animation 8 pha theo bản thiết kế, sprite sheet img/fx_hoa_cau_anim.png (18 khung 64px × 3 hàng cấp) ----
// tư thế chuẩn bị → tụ hỏa → hình thành → phóng ra → bay → va chạm → tan biến → kết thúc. Sinh lại sheet: tools/gen_fireball.py
const HC = {sheet: 'img/fx_hoa_cau_anim.png', N: 64, rest: .8,
  phases: [['prep', .2], ['ignite', .2], ['form', .2], ['launch', .2], ['fly', .6], ['hit', .3], ['fade', .3], ['end', .2]]};
const HC_TIER_NAME = ['Hỏa Cầu Nhỏ', 'Hỏa Cầu Trung', 'Hỏa Cầu Lớn'];
const hcTier = lv => lv >= 5 ? 2 : lv >= 3 ? 1 : 0;           // cấp 1–2 Nhỏ · 3–4 Trung · 5 Lớn
const HC_BALL_DX = {launch: 2, fly: 8};                          // tâm cầu lệch so với tâm khung (px sheet)
function hcAt(e){                                               // e: giây tính từ lúc bắt đầu thi triển
  let acc = 0;
  for (const [name, d] of HC.phases){ if (e < acc + d) return {name, k: (e - acc) / d}; acc += d; }
  return null;
}
function hcFrame(ph, t){
  const k = ph.k, q = n => Math.min(n - 1, Math.floor(k * n));
  return {ignite: q(3), form: 3 + q(3), launch: 6, fly: 7 + Math.floor(t * 14) % 4, hit: 11 + q(3), fade: 14 + q(2), end: 16 + q(2)}[ph.name] ?? -1;
}
function hcDraw(g, sheet, tier, f, cx, cy, sc = 1){
  if (!sheet || f < 0) return;
  const N = HC.N, d = Math.round(N * sc);
  g.globalAlpha = 1;
  g.drawImage(sheet, f * N, tier * N, N, N, Math.round(cx - d / 2), Math.round(cy - d / 2), d, d);
}
const hcFlashCache = new WeakMap();
function hcFlash(img){                                          // bóng sáng của quái lúc trúng hỏa cầu
  let c = hcFlashCache.get(img); if (c) return c;
  c = document.createElement('canvas'); c.width = img.naturalWidth; c.height = img.naturalHeight;
  const x = c.getContext('2d'); x.drawImage(img, 0, 0); x.globalCompositeOperation = 'source-atop'; x.fillStyle = '#fff4d0'; x.fillRect(0, 0, c.width, c.height);
  hcFlashCache.set(img, c); return c;
}
let skEl = 'hoa', skSel = 'liet_diem', skFade = 0, skPick = null, skAnimT0 = 0;
let skScrollEl = '';   // hệ của lần vẽ cây trước: cùng hệ thì giữ vị trí cuộn
// Chiến đấu: ô 0 = ĐÒN THƯỜNG (Hỏa Cầu / Thủy Cầu, luôn sẵn có, không dùng điểm) · ô 1 = KỸ NĂNG chủ động (tung khi đầy nộ)
// Nộ: mỗi đòn đánh thường +RAGE_HIT, đủ RAGE_MAX thì tung kỹ năng ở ô 1 (khớp SkillData.RagePerHit / RageMax ở server)
const RAGE_HIT = 25, RAGE_MAX = 100, RAGE_HITS = Math.ceil(RAGE_MAX / RAGE_HIT);
const SLOT_NAMES = ['Đòn thường', 'Kỹ năng'], SLOT_IDX = [0, 1];
const fitsSlot = (s, i) => !!s && (i === 0 ? s.category === 'Đòn thường' : ['Công','Tuyệt kỹ','Thủ','Khống','Thân pháp'].includes(s.category));
const skTree = s => s.category === 'Đòn thường' ? 'basic' : (s.category === 'Căn cơ' || s.category === 'Bị động') ? 'passive' : 'active';
const skBasicId = () => (S.skillSlots && S.skillSlots[0]) || 'hoa_cau';
// Công pháp kích hoạt: chỉ một hệ, quyết định đòn thường; bị động hệ khác chỉ phát huy SK_INACTIVE (khớp CultivationManuals.InactiveRate)
const SK_INACTIVE = .5;
const skActive = () => S?.activeManual || skById(skBasicId())?.element || 'hoa';
const skRate = el => el === skActive() ? 1 : SK_INACTIVE;
// Hiệu ứng phụ (khớp SkillSecondaryEffects.Chance, cân bằng 11/2026): chủ động 1%/cấp + mỗi cấp bị động cùng hệ 0.5%, tối đa 50%.
// Luôn hiện số thật; hiệu ứng lên quái chỉ có tác dụng khi kích hoạt công pháp cùng hệ (skSecondaryOn).
const SK_SEC_PASSIVE = .5, SK_SEC_MAX = 50, SK_SEC_BASIC = .5;   // SK_SEC_BASIC khớp SkillSecondaryEffects.BasicChanceRate
const skSecRound = v => Math.round(v * 100) / 100;
const skPassiveSecondary = (el, override) => DATA.skillTree.reduce((a, o) => o.element === el && skTree(o) === 'passive'
  ? a + SK_SEC_PASSIVE * Math.max(0, Math.min(o.maxLv, override?.id === o.id ? override.lv : skLv(o.id))) : a, 0);
function skSecondaryChance(skill, level){
  const e = skill.secondaryEffect;
  return e ? skSecRound(Math.min(e.maxChance ?? SK_SEC_MAX, e.chancePerLv * Math.max(0, Math.min(skill.maxLv, level)) + skPassiveSecondary(skill.element))) : 0;
}
const skSecondaryOn = skill => skill.secondaryEffect?.target !== 'monster' || skill.element === skActive();
/** Bị động: hiệu ứng phụ mà nó cộng cho chiêu chủ động cùng hệ. */
const skSecondaryOfElement = el => DATA.skillTree.find(o => o.element === el && o.secondaryEffect)?.secondaryEffect;
/** Dòng "Hiệu ứng phụ" dùng chung cho tooltip và bảng chi tiết: chủ động hiện tổng tỉ lệ, bị động hiện phần nó cộng thêm. */
function skSecondaryHtml(s, lv, next, cls){
  const el = elOf(s.element), off = ` <b class="sk-sec-off">Chưa có tác dụng: cần kích hoạt công pháp hệ ${el.name}.</b>`;
  // Chiêu chủ động kèm hồi máu (khớp SkillSecondaryEffects.CastHeal): Mộc hồi 5% máu tối đa cuối lượt · Thủy hút 10% sát thương, tối đa 8% máu tối đa
  const dmgActive = skTree(s) === 'active' && s.dmgBase > 0;
  const castHeal = dmgActive && s.element === 'moc' ? `<p class="${cls}">Hồi phục: mỗi lần tung chiêu hồi <b style="color:${HEAL_COL_SK}">5% máu tối đa</b> cuối lượt nếu còn sống.</p>`
    : dmgActive && s.element === 'thuy' ? `<p class="${cls}">Hút máu: mỗi lần tung chiêu hồi <b style="color:${HEAL_COL_SK}">10% sát thương gây ra</b>, tối đa 8% máu tối đa.</p>` : '';
  return castHeal + skSecondaryEffectHtml(s, lv, next, cls, el, off);
}
const HEAL_COL_SK = '#8bdea0';
function skSecondaryEffectHtml(s, lv, next, cls, el, off){
  if (s.secondaryEffect) {
    const e = s.secondaryEffect, act = e.chancePerLv * Math.max(0, Math.min(s.maxLv, Math.max(1, lv))), pas = skSecRound(skPassiveSecondary(s.element));
    return `<p class="${cls}">Hiệu ứng phụ: <b style="color:${el.color}">${skSecondaryChance(s, Math.max(1, lv))}% ${e.name}</b>${next > lv && lv > 0 ? ` → ${skSecondaryChance(s, next)}% ở Lv. ${next}` : ''} (chủ động ${act}% + bị động ${pas}%, tối đa ${e.maxChance ?? SK_SEC_MAX}%). ${e.description}${skSecondaryOn(s) ? '' : off}</p>`;
  }
  if (skTree(s) === 'basic') {   // khớp SkillSecondaryEffects.BasicChance: ½ tỉ lệ chiêu chủ động cùng hệ cao nhất (gồm bị động), tối đa 25%
    const be = skSecondaryOfElement(s.element);
    if (!be || be.target !== 'monster') return '';
    const best = Math.max(0, ...DATA.skillTree.filter(o => o.element === s.element && o.secondaryEffect).map(o => skSecondaryChance(o, skLv(o.id))));
    return `<p class="${cls}">Hiệu ứng phụ: <b style="color:${el.color}">${skSecRound(best * SK_SEC_BASIC)}% ${be.name}</b> mỗi đòn thường trúng (bằng ½ tỉ lệ chiêu chủ động hệ ${el.name} cao nhất, tối đa ${(be.maxChance ?? SK_SEC_MAX) * SK_SEC_BASIC}%; liên kích không gây). ${be.description}${s.element === skActive() ? '' : off}</p>`;
  }
  const e = skTree(s) === 'passive' && skSecondaryOfElement(s.element);
  if (!e) return '';
  const own = skSecRound(SK_SEC_PASSIVE * Math.max(0, Math.min(s.maxLv, lv)));
  return `<p class="${cls}">Hiệu ứng phụ: <b style="color:${el.color}">+${own}% ${e.name}</b>${next > lv ? ` → +${skSecRound(SK_SEC_PASSIVE * next)}% ở Lv. ${next}` : ''} cho chiêu chủ động hệ ${el.name} (+${SK_SEC_PASSIVE}% mỗi cấp, tổng tối đa ${e.maxChance ?? SK_SEC_MAX}%).${e.target !== 'monster' || s.element === skActive() ? '' : off}</p>`;
}
/** Ô chiến đấu (dùng chung cho Công pháp và Hành trang). */
function skSlotsHtml(cls = ''){
  return SLOT_IDX.map(i => {
    const id = i === 0 ? skBasicId() : (S.skillSlots || [])[1], s = id && skById(id), pick = skPick && fitsSlot(skById(skPick), i);
    const tip = s ? `${SLOT_NAMES[i]}: ${s.name}${i ? ` · Lv. ${skLv(id)}` : ` · mỗi lượt`}&#10;${s.effect}` : `${SLOT_NAMES[i]}: trống&#10;Chọn một kỹ năng chủ động đã lĩnh ngộ`;
    return `<button class="sk-slot ${i === 1 ? 'ult' : ''} ${s ? 'has' : ''} ${pick ? 'pick' : ''} ${cls}" data-slot="${i}" data-tip="${tip}" ${s && i ? `draggable="true" data-slotsk="${id}"` : ''}>
      ${s ? `<img style="--sk-icon-filter:${skIconStyle(s)}" src="${skIcon(s)}" alt="">` : `<span class="emp">★</span>`}<small>${SLOT_NAMES[i]}</small></button>`;
  }).join('');
}
try { skEl = localStorage.getItem('van-dao-sk-el') || 'hoa'; skSel = localStorage.getItem('van-dao-sk-sel') || 'liet_diem'; } catch(e){}
const SK_CAT = {'Căn cơ':'#c9a86a', 'Bị động':'#5fbf9a', 'Đòn thường':'#f8b04a', 'Công':'#f08a2a', 'Thủ':'#d8b04c', 'Khống':'#e0521e', 'Thân pháp':'#f8d25a', 'Tuyệt kỹ':'#ff5a3a'};
const SK_TYPE = {basic: 'Đánh thường', active: 'Chủ động', passive: 'Bị động'};
const skById = id => DATA.skillTree.find(s => s.id === id);
const skOfEl = el => DATA.skillTree.filter(s => s.element === el);
const skLv = id => S.skills[id] || 0;
const skCost = (s, lv) => lv === 0 ? s.cost : 1 + Math.floor(lv / 2);
const elOf = id => { const e=DATA.elements.find(e=>e.id===id); return e ? {...e,open:!!S?.unlockedElements?.includes(id)} : undefined; };
// Hệ chưa mở: tiến độ lĩnh ngộ bí kíp (CultivationManuals.Required = 10 cuốn, mỗi cuốn 10%).
const SK_MANUAL_NEED = 10;
const skManualN = el => Math.min(SK_MANUAL_NEED, S?.manualProgress?.[el.id] || 0);
const skManualHint = el => { const n = skManualN(el);
  return `Lĩnh ngộ bí kíp ${n}/${SK_MANUAL_NEED} (${Math.round(n * 100 / SK_MANUAL_NEED)}%) · dùng bí kíp trong hành trang, đủ ${SK_MANUAL_NEED} cuốn để mở cây kỹ năng`; };
/** Thanh tiến độ lĩnh ngộ bí kíp của hệ chưa mở. */
const skManualBar = el => { const n = skManualN(el);
  return `<span class="sk-manual" role="progressbar" aria-label="Lĩnh ngộ bí kíp hệ ${el.name}" aria-valuemin="0" aria-valuemax="${SK_MANUAL_NEED}" aria-valuenow="${n}" style="--c:${el.color}"><i style="width:${n * 100 / SK_MANUAL_NEED}%"></i></span>`; };
// Tranh cùng hệ được phân biệt bằng bảng màu riêng ở mọi ô và phần xem trước.
const SK_ART = {thuy_than_phap:'huyen_minh', thai_hu_thuy:'thuy_linh_chan_y', thuy_dao_hop_nhat:'thuy_linh_can',
  // Đại Thừa: tạm dùng icon chiêu bậc dưới, đổi màu ở SK_ICON_FILTER
  thuy_dao_dai_thua:'thuy_linh_chan_y', thai_so_moc:'hon_nguyen_moc', moc_dao_dai_thua:'moc_dao_hop_nhat',
  thai_so_tho:'hon_nguyen_tho', tho_dao_dai_thua:'tho_dao_hop_nhat', thai_so_loi:'hon_nguyen_loi', loi_dao_dai_thua:'loi_dao_hop_nhat',
  thai_so_bang:'hon_nguyen_bang', bang_dao_dai_thua:'bang_dao_hop_nhat', thai_so_phong:'hon_nguyen_phong', phong_dao_dai_thua:'phong_dao_hop_nhat'};
const SK_ICON_FILTER = {
  thuy_dao_hop_nhat:'hue-rotate(25deg) brightness(1.2)',
  thuy_dao_dai_thua:'hue-rotate(-20deg) brightness(1.25)',
  thai_so_moc:'hue-rotate(30deg) saturate(1.3) brightness(1.15)', moc_dao_dai_thua:'hue-rotate(35deg) brightness(1.2)',
  thai_so_tho:'hue-rotate(-15deg) saturate(1.4) brightness(1.15)', tho_dao_dai_thua:'hue-rotate(-15deg) brightness(1.2)', thai_so_loi:'hue-rotate(25deg) saturate(1.3) brightness(1.2)', loi_dao_dai_thua:'hue-rotate(25deg) brightness(1.2)',
  thai_so_bang:'hue-rotate(-20deg) saturate(1.3) brightness(1.15)', bang_dao_dai_thua:'hue-rotate(-20deg) brightness(1.2)', thai_so_phong:'hue-rotate(25deg) saturate(1.3) brightness(1.15)', phong_dao_dai_thua:'hue-rotate(25deg) brightness(1.2)'
};
const SK_FINAL_ART = {};
for (const element of ['hoa','thuy','moc','tho','loi','bang','gio'])
  for (const realm of ['do_kiep','chan_tien','kim_tien'])
    for (const tree of ['active','passive']) {
      const id = `${element}_${realm}_${tree}`;
      if (realm === 'kim_tien' && tree === 'passive') continue;   // bị động Kim Tiên: icons/passive (SK_PASSIVE_ICON)
      SK_FINAL_ART[id] = `img/final_realms/skills/${id}.png`;
      SK_ICON_FILTER[id] = 'none';
    }
// Thái Ất (12/2026, cảnh giới 11): chưa có icon riêng → icon Kim Tiên cùng hệ + bộ lọc tím tinh vân (chờ Codex: docs/plans/thai-at-art-codex.md).
const SK_THAI_AT_REALM = 11, SK_THAI_AT_TINT = 'sepia(.3) saturate(1.6) hue-rotate(215deg) brightness(1.12)';
for (const element of ['hoa','thuy','moc','tho','loi','bang','gio']) {
  SK_FINAL_ART[`${element}_thai_at_active`] = `img/final_realms/skills/${element}_kim_tien_active.png`;
  SK_ICON_FILTER[`${element}_thai_at_active`] = SK_THAI_AT_TINT;
}
// Icon bị động mới (icons/passive/<id>.png, 256×256, đúng id kỹ năng). Bị động chưa có icon riêng dùng icon bị động cùng hệ, cùng cảnh giới.
const SK_PASSIVE_ICON = new Set('bang_kim_tien_passive gio_kim_tien_passive hoa_kim_tien_passive loi_kim_tien_passive moc_kim_tien_passive tho_kim_tien_passive thuy_kim_tien_passive kim_tien_kim_o_than_viem kim_tien_kim_ba_thien_thuy kim_tien_bat_hu_linh_can kim_tien_kim_than_tran_the kim_tien_kim_tieu_loi_an kim_tien_kim_phach_han_dao kim_tien_kim_phong_tieu_dao bang_chan_tien_passive bang_cobang_dao_dai_thua bang_dao_hop_nhat bang_do_kiep_passive bang_linh_can bang_linh_chan_y bang_tam bang_than_phap_than bat_dong_son bich_hai cuu_thien_chan_y cuu_tieu_chan_y dia_mach dien_tam gio_chan_tien_passive gio_do_kiep_passive han_khi han_trieu hau_tho_can_co hau_tho_phap_than hoa_chan_tien_passive hoa_dao_dai_thua hoa_dao_hop_nhat hoa_do_kiep_passive hoa_linh_can hoa_linh_chan_y hoa_tam hoa_than_phap hoa_the hoa_tu hoi_xuan huyen_bang_chan_the huyen_minh khinh_than kho_moc_phung_xuan kiep_loi lieu_nguyen loi_chan_tien_passive loi_dao_dai_thua loi_dao_hop_nhat loi_do_kiep_passive loi_linh_can loi_linh_chan_y loi_tam loi_than_phap_than loi_the moc_chan_tien_passive moc_dao_dai_thua moc_dao_hop_nhat moc_do_kiep_passive moc_linh_can moc_linh_chan_y moc_tam ngung_han nhu_thuy phan_cot phong_dao_dai_thua phong_dao_hop_nhat phong_linh_can phong_linh_chan_y phong_nhan_tam phong_tam phong_than_phap_than phong_y phuong_hoang sinh_tuc thach_bi thai_hu_bang thai_hu_hoa thai_hu_loi thai_hu_moc thai_hu_phong thai_hu_tho thai_hu_thuy thanh_bi thanh_de_phap_than tho_chan_tien_passive tho_dao_dai_thua tho_dao_hop_nhat tho_do_kiep_passive tho_linh_can tho_linh_chan_y tho_tam thuy_chan_tien_passive thuy_dao_dai_thua thuy_dao_hop_nhat thuy_do_kiep_passive thuy_linh_can thuy_linh_chan_y thuy_than_phap thuy_thuan tieu_dao_du tinh_thuy tran_nhac tu_dien van_moc_dong_sinh vinh_dong'.split(' '));
function skPassiveIconId(s){
  if (SK_PASSIVE_ICON.has(s.id)) return s.id;
  if (skTree(s) !== 'passive') return null;
  if (s.minRealm === SK_THAI_AT_REALM && SK_PASSIVE_ICON.has(`${s.element}_kim_tien_passive`)) return `${s.element}_kim_tien_passive`;   // tạm: icon Kim Tiên cùng hệ
  return DATA.skillTree.find(o => o.element === s.element && o.minRealm === s.minRealm && o.id !== s.id && SK_PASSIVE_ICON.has(o.id))?.id
    || DATA.skillTree.find(o => o.element === s.element && skTree(o) === 'passive' && SK_PASSIVE_ICON.has(o.id))?.id || null;
}
const skIconStyle = s => skPassiveIconId(s) ? (s.minRealm === SK_THAI_AT_REALM && skPassiveIconId(s) !== s.id ? SK_THAI_AT_TINT : 'none') : (SK_ICON_FILTER[s.id] || 'none');
const skIcon = s => skPassiveIconId(s) ? `icons/passive/${skPassiveIconId(s)}.png` : (SK_FINAL_ART[s.id] || `img/sk_${SK_ART[s.id] || s.id}.png`);
const skFactor = (s, lv) => lv > 0 ? lv + (s.lead || 0) : 0;
const realmName = i => DATA.realms[i]?.name || DATA.lockedRealms?.[i - DATA.realms.length] || '?';

/** Trạng thái một kỹ năng: locked · avail (lĩnh ngộ / nâng được) · learned · max, kèm danh sách điều kiện. */
function skState(s){
  const el = elOf(s.element), lv = skLv(s.id), max = lv >= s.maxLv, cost = skCost(s, lv);
  const reqs = [{ok: S.realm >= s.minRealm, t: `${realmName(s.minRealm)} cảnh`}]
    .concat(s.req.map(r => { const [rid, rl] = r.split(':'); return {ok: skLv(rid) >= +rl, t: `${skById(rid).name} Lv. ${rl}`}; }));
  if (s.book) reqs.push({ok: lv > 0, t: `${(typeof ITEM !== 'undefined' && ITEM[s.book]?.name) || 'Bí kíp bị động'} (Tạp Hóa VIP)`});   // bị động học từ bí kíp
  const base = reqs.length;
  if (!max && cost > 0) reqs.push({ok: S.skillPoints >= cost, t: `${cost} điểm kỹ năng`});
  const why = (el.open ? [] : ['Cần học bí kíp công pháp hệ này']).concat(reqs.filter(r => !r.ok).map(r => 'Cần ' + r.t));
  const reqOk = el.open && reqs.slice(0, base).every(r => r.ok);
  const st = max ? 'max' : why.length ? (lv > 0 ? 'learned' : 'locked') : 'avail';
  return {lv, st, why, reqs, cost, max, reqOk, learned: lv > 0};
}
const pct1 = v => (Math.round(v * 10) / 10) + '%';
/** Bảng màu nước (tối → sáng) cho hoạt ảnh hệ Thủy. */
const WP = ['#0a2350', '#1a52a8', '#3189e6', '#79c6ff', '#e4f6ff'];
// ---- Thương Hải Quyết: thủy long theo bản thiết kế (img/fx_thuy_long.png, 20 khung 285×157 xếp ngang) ----
// 0–5 xoáy nước tụ · 6–11 rồng trồi lên · 12–14 rồng lao tới · 15–17 phun thủy triều · 18–19 tan biến
const TL = {src: 'img/fx_thuy_long.png', fw: 285, fh: 157};
const tlImg = new Image(); tlImg.src = TL.src;
/** Khung thủy long ở tiến độ s của lượt (0–1): f = khung, at = 'hero' (trước mặt tu sĩ) · 'fly' (k: 0→1 lao tới) · 'target' (trước quái). */
function tlFrame(s){
  if (s < 0) return null;
  if (s < .2) return {f: Math.min(5, Math.floor(s / .2 * 6)), at: 'hero'};
  if (s < .38) return {f: 6 + Math.min(5, Math.floor((s - .2) / .18 * 6)), at: 'hero'};
  if (s < .5) return {f: 12 + Math.min(2, Math.floor((s - .38) / .12 * 3)), at: 'fly', k: (s - .38) / .12};
  if (s < .75) return {f: 15 + Math.min(2, Math.floor((s - .5) / .25 * 3)), at: 'target'};
  if (s < .9) return {f: 18 + Math.min(1, Math.floor((s - .75) / .15 * 2)), at: 'target'};
  return null;
}
/** Vẽ thủy long: hx = mép trước tu sĩ, tx = tâm quái, cy = ngang ngực (cùng hệ toạ độ của g2), h = chiều cao nhân vật. */
function tlDraw(g2, s, hx, tx, cy, h){
  const fr = tlFrame(s); if (!fr || !tlImg.complete || !tlImg.naturalWidth) return false;
  const k = h * 1.45 / TL.fh, w = TL.fw * k, hh = TL.fh * k;
  const tgtX = tx - w * .3;                                       // khung phun nước: đầu rồng bên trái, thủy triều bên phải đập vào quái
  const x = fr.at === 'hero' ? hx + w * .25 : fr.at === 'fly' ? hx + w * .25 + (tgtX - hx - w * .25) * fr.k : tgtX;
  g2.save(); g2.imageSmoothingEnabled = true; g2.imageSmoothingQuality = 'high';
  g2.drawImage(tlImg, fr.f * TL.fw, 0, TL.fw, TL.fh, x - w / 2, cy - hh / 2, w, hh);
  g2.restore();
  return true;
}
// ---- Thủy Lao Bạo: lao cầu phù văn theo bản thiết kế (img/fx_thuy_lao.png, 25 khung 160×160 xếp ngang) ----
// 0–4 xoáy nước tụ · 5–6 lưỡi nước khép lại · 7–10 lao cầu phù văn giam quái · 11–12 dồn nén · 13–21 nổ băng · 22–24 tan biến
const TLAO = {src: 'img/fx_thuy_lao.png', fw: 160, fh: 160};
const tlaoImg = new Image(); tlaoImg.src = TLAO.src;
const TLAO_SEG = [[0, .12, 0, 4], [.12, .22, 5, 6], [.22, .5, 7, 10], [.5, .6, 11, 12], [.6, .82, 13, 21], [.82, .95, 22, 24]];
/** Khung Thủy Lao ở tiến độ s của lượt (0–1), −1 = không vẽ. */
function tlaoFrame(s){
  const g = TLAO_SEG.find(([a, b]) => s >= a && s < b); if (!g) return -1;
  const [a, b, f0, f1] = g, n = f1 - f0 + 1;
  return f0 + Math.min(n - 1, Math.floor((s - a) / (b - a) * n));
}
/** Vẽ Thủy Lao bao lấy quái: tx, cy = tâm quái, h = chiều cao nhân vật (cùng hệ toạ độ của g2). */
function tlaoDraw(g2, s, tx, cy, h){
  const f = tlaoFrame(s); if (f < 0 || !tlaoImg.complete || !tlaoImg.naturalWidth) return false;
  const d = h * 1.7;
  g2.save(); g2.imageSmoothingEnabled = true; g2.imageSmoothingQuality = 'high';
  g2.drawImage(tlaoImg, f * TLAO.fw, 0, TLAO.fw, TLAO.fh, tx - d / 2, cy - d / 2, d, d);
  g2.restore();
  return true;
}
// ---- Vạn Thủy Tiễn: mưa tên nước theo bản thiết kế ----
// img/fx_thuy_tien.png (8 khung 160×160): 0–5 xoáy nước tụ · 6–7 năm tên nước hiện hình quạt
// img/fx_thuy_tien_x.png: tách riêng từng mũi tên (5 hàng = 5 mũi, từ trên xuống; đã xoay nằm ngang quanh tâm quạt px, py)
//   cột 0–1 quạt quay ngang · 2–5 tên lấp lánh chờ bắn · 6–9 tên kéo sóng nước khi bay · 10–12 đâm trúng · 13–16 tan biến
const TTIEN = {src: 'img/fx_thuy_tien.png', fw: 160, fh: 160};
const ttienImg = new Image(); ttienImg.src = TTIEN.src;
const TTX = {src: 'img/fx_thuy_tien_x.png', fw: 160, fh: 160, px: 27.45, py: 79.2, th: [-27, -12, 0, 12, 27], tip: [122, 131, 148, 131, 122]};
const ttxImg = new Image(); ttxImg.src = TTX.src;
const TTX_ORDER = [2, 1, 3, 0, 4];                                        // thứ tự bắn: mũi giữa trước, rồi xen kẽ hai bên
/** Vẽ Vạn Thủy Tiễn: hx = mép trước tu sĩ, tx = tâm quái, cy = ngang ngực, h = chiều cao nhân vật (cùng hệ toạ độ của g2). */
function ttienDraw(g2, s, hx, tx, cy, h){
  if (s < 0 || s >= .86 || !ttienImg.complete || !ttienImg.naturalWidth) return false;
  const d = h * 1.3, heroX = hx + d * .45, sc = d / TTX.fw;
  g2.save(); g2.imageSmoothingEnabled = true; g2.imageSmoothingQuality = 'high';
  if (s < .25){                                                           // xoáy nước tụ → năm tên hiện hình quạt
    const f = s < .15 ? Math.min(5, Math.floor(s / .15 * 6)) : 6 + Math.min(1, Math.floor((s - .15) / .1 * 2));
    g2.drawImage(ttienImg, f * TTIEN.fw, 0, TTIEN.fw, TTIEN.fh, heroX - d / 2, cy - d / 2, d, d);
  } else if (ttxImg.complete && ttxImg.naturalWidth){
    const pvX = heroX - d / 2 + TTX.px * sc, pvY = cy - d / 2 + TTX.py * sc;      // tâm quạt trước mặt tu sĩ
    const lay = (col, k, x, y, ang, a = 1) => {
      g2.save(); g2.globalAlpha = a; g2.translate(x, y); g2.rotate(ang);
      g2.drawImage(ttxImg, col * TTX.fw, k * TTX.fh, TTX.fw, TTX.fh, -TTX.px * sc, -TTX.py * sc, d, d);
      g2.restore();
    };
    TTX_ORDER.forEach((k, n) => {
      const L = .3 + n * .05, FLY = .13, HIT = .18, th = TTX.th[k] * Math.PI / 180, tipLen = (TTX.tip[k] - TTX.px) * sc;
      const ay = cy + h * .1 + (k - 2) * h * .05, aim = Math.atan2(ay - pvY, tx - pvX);     // mỗi mũi nhắm một điểm trên thân quái
      const ex = tx - Math.cos(aim) * tipLen, ey = ay - Math.sin(aim) * tipLen;             // vị trí tâm quạt khi mũi tên cắm vào quái
      if (s < L){                                                         // chờ trong đội hình quạt
        const col = s < .275 ? 0 : s < .3 ? 1 : 2 + (Math.floor(s * 40) + k) % 4;
        lay(col, k, pvX, pvY, th);
      } else if (s < L + FLY){                                            // lần lượt từng mũi lao đi, quay mũi về phía quái, kéo sóng nước
        const q = (s - L) / FLY, e = q * q * (3 - 2 * q), ang = th + (aim - th) * Math.min(1, q * 3);
        lay(6 + Math.min(3, Math.floor(q * 4)), k, pvX + (ex - pvX) * e, pvY + (ey - pvY) * e, ang);
      } else if (s < L + FLY + HIT){                                      // cắm vào quái: sóng nước vỡ rồi tan
        const q = (s - L - FLY) / HIT;
        lay(10 + Math.min(6, Math.floor(q * 7)), k, ex, ey, aim, 1 - q * .4);
      }
    });
  }
  g2.restore();
  return true;
}
// ---- Thủy Nguyệt Trảm: trăng nước lưỡi liềm (img/fx_thuy_nguyet.png, 22 khung 160×160 xếp ngang) ----
// 0–5 xoáy nước tụ · 6–9 trăng lưỡi liềm ngưng hình · 10–13 trăng bay (lặp, kéo bóng mờ) · 14–21 nổ băng nước trên quái
const TNG = {src: 'img/fx_thuy_nguyet.png', fw: 160, fh: 160};
const tngImg = new Image(); tngImg.src = TNG.src;
const TNG_SEG = [[0, .15, 0, 5, 'hero'], [.15, .27, 6, 9, 'hero'], [.27, .47, 10, 13, 'fly'], [.47, .85, 14, 21, 'target']];
/** Vẽ Thủy Nguyệt Trảm: hx = mép trước tu sĩ, tx = tâm quái, cy = ngang ngực, h = chiều cao nhân vật (cùng hệ toạ độ của g2). */
function tngDraw(g2, s, hx, tx, cy, h){
  const seg = TNG_SEG.find(([a, b]) => s >= a && s < b); if (!seg || !tngImg.complete || !tngImg.naturalWidth) return false;
  const [a, b, f0, f1, at] = seg, n = f1 - f0 + 1, k = (s - a) / (b - a);
  const d = h * (at === 'target' ? 1.4 : 1.1), heroX = hx + d * .4, tgtX = tx - d * .1;
  const blit = (f, x, y, alpha = 1) => { g2.globalAlpha = alpha; g2.drawImage(tngImg, f * TNG.fw, 0, TNG.fw, TNG.fh, x - d / 2, y - d / 2, d, d); };
  g2.save(); g2.imageSmoothingEnabled = true; g2.imageSmoothingQuality = 'high';
  if (at === 'fly'){                                                // trăng lao tới, xoay vân nước, kéo 3 bóng mờ phía sau
    const e = k * k * (3 - 2 * k), f = f0 + Math.floor(k * n * 2) % n, pos = q => heroX + (tgtX - heroX) * q;
    g2.globalCompositeOperation = 'lighter';
    for (let i = 3; i >= 1; i--) if (e - i * .07 > 0) blit(f0 + (f - f0 + i) % n, pos(e - i * .07), cy, .22 / i);
    g2.globalCompositeOperation = 'source-over';
    blit(f, pos(e), cy);
  } else blit(f0 + Math.min(n - 1, Math.floor(k * n)), at === 'hero' ? heroX : tx, cy);
  g2.restore();
  return true;
}
// ---- Đòn thường hệ Thủy theo bản thiết kế (img/fx_thuy_thuong.png, 14 khung 128×128 xếp ngang) ----
// Thủy Cầu: 0–3 xoáy tụ cầu · 4–7 cầu nước xoay khi bay · 8–13 vỡ băng nước
// nhịp đòn thường: tụ .00–.30 · bay .30–.45 · trúng .45
const TBASIC = {src: 'img/fx_thuy_thuong.png', fw: 128, fh: 128};
const tbImg = new Image(); tbImg.src = TBASIC.src;
/** Vẽ đòn thường hệ Thủy: kind = water_ball · (hx, hy) tay tu sĩ · (tx, ty) tâm quái · h chiều cao nhân vật · t giây (cùng hệ toạ độ của g2). */
function tbDraw(g2, kind, s, hx, hy, tx, ty, h, t){
  if (s < 0 || !tbImg.complete || !tbImg.naturalWidth) return false;
  const blit = (f, x, y, d, a = 1, dx = 0) => { g2.globalAlpha = a; g2.drawImage(tbImg, f * TBASIC.fw, 0, TBASIC.fw, TBASIC.fh, x - d / 2 - dx, y - d / 2, d, d); };
  const lerp = (a, b, k) => a + (b - a) * k;
  g2.save(); g2.imageSmoothingEnabled = true; g2.imageSmoothingQuality = 'high';
  if (kind === 'water_ball'){                                              // Thủy Cầu: xoáy tụ cầu → cầu nước xoay bay thẳng → vỡ băng nước
    const d = h * 1.3, sx = hx + d * .2;
    if (s < .3) blit(Math.min(3, Math.floor(s / .3 * 4)), sx, hy, d);
    else if (s < .45){
      const k = (s - .3) / .15, f = 4 + Math.floor(t * 16) % 4, x = lerp(sx, tx, k), y = lerp(hy, ty, k);
      g2.globalCompositeOperation = 'lighter';
      for (let i = 3; i >= 1; i--) if (k - i * .12 > 0) blit(f, lerp(sx, tx, k - i * .12), lerp(hy, ty, k - i * .12), d * (1 - i * .12), .25 / i);
      g2.globalCompositeOperation = 'source-over';
      blit(f, x, y, d);
    } else if (s < .72) blit(8 + Math.min(5, Math.floor((s - .45) / .27 * 6)), tx, ty, h * 1.15);
  }
  g2.restore();
  return true;
}
/** Bộ lọc màu đổi hiệu ứng lửa (fx_hoa_*) sang lam cho chiêu hệ Thủy. */
const WET_FILTER = 'hue-rotate(185deg) saturate(1.15)';
function skPassive(s, lv){
  const fire = s.element === 'hoa';
  const P = [['atkPct','Tấn công'],['defPct', fire ? 'Phòng thủ (kháng Hỏa)' : 'Phòng thủ'],['hpPct','Máu'],['crit', fire ? 'Chí mạng Hỏa' : 'Chí mạng'],['speed','Né tránh'],['qiPct','Tốc độ tu luyện'],['monAtkDown','Công của địch −'],['skillPct', fire ? 'Sát thương Hỏa' : 'Sát thương chiêu thức'],['pen', fire ? 'Xuyên thấu Hỏa' : 'Xuyên thấu']];
  const r = skRate(s.element);                                    // hệ không kích hoạt: bị động chỉ còn 50%
  return P.filter(([k]) => s[k]).map(([k, n]) => [n, s[k] * skFactor(s, lv) * (k === 'monAtkDown' && s.element !== skActive() ? 0 : r), s[k] * skFactor(s, Math.min(s.maxLv, lv + 1)) * (k === 'monAtkDown' && s.element !== skActive() ? 0 : r)]);
}

function renderSkill(){
  const pane = $('pane-skill'); if (!pane || !S) return;
  // Hai ô chiến đấu là giới hạn cache: nạp sớm để lần tung chiêu đầu không giật.
  if (typeof fireFxAvailable === 'function'){
    fireFxAvailable(skBasicId(),S.realm);
    if (S.skillSlots?.[1]) fireFxAvailable(S.skillSlots[1],S.realm);
  }
  const el = elOf(skEl) || elOf(DATA.elements[0].id), list = skOfEl(el.id);
  // giữ vị trí cuộn của cây khi vẽ lại (đồng bộ, nâng cấp…); đổi sang hệ khác thì về đầu cây
  const SCROLLERS = '.sk-path-scroll', host = pane.closest('aside.book'), hostTop = host?.scrollTop;
  const keep = skScrollEl === el.id ? [pane.scrollTop, [...pane.querySelectorAll(SCROLLERS)].map(x => [x.scrollTop, x.scrollLeft])] : null;
  skScrollEl = el.id;
  if (!skById(skSel) || skById(skSel).element !== el.id) skSel = (list.find(s => skTree(s) === 'active') || list[0]).id;
  // đòn thường dùng chung mọi hệ (Hỏa Cầu): hệ chưa có đòn thường riêng thì hiện đòn thường chung
  const act = S.skillSlots?.[1] && skById(S.skillSlots[1]);
  const runEl = elOf(skActive()), runBasic = skById(skBasicId()), isRun = el.id === runEl?.id;
  // ô đòn thường trên thanh: hiện đòn thường của hệ đang xem (hệ chưa có đòn thường riêng thì hiện đòn đang dùng)
  const tabBasic = list.find(s => skTree(s) === 'basic') || runBasic;
  const WX = Object.fromEntries(Object.entries({
    moc: 'Mộc khắc Thổ · bị Lôi khắc', gio: 'Phong (nhóm Mộc) khắc Thổ · bị Lôi khắc', hoa: 'Hỏa khắc Lôi · bị Thủy, Băng khắc',
    tho: 'Thổ khắc Thủy, Băng · bị Mộc, Phong khắc', loi: 'Lôi khắc Mộc, Phong · bị Hỏa khắc',
    thuy: 'Thủy khắc Hỏa · bị Thổ khắc', bang: 'Băng (nhóm Thủy) khắc Hỏa · bị Thổ khắc',
  }).map(([id, text]) => [id, `&#10;Ngũ hành: ${text} · khắc +20% sát thương, bị khắc −20%`]));
  const learnable = list.filter(s => skTree(s) !== 'basic' && skState(s).st === 'avail').length;
  pane.innerHTML = `<div class="sk2" style="--ec:${el.color};--ec2:${el.color2}">
    <nav class="sk-els" role="tablist" aria-label="Hệ tu luyện">${DATA.elements.map(e => elOf(e.id)).map(e => `<button role="tab" class="${e.id === el.id ? 'on' : ''} ${e.open ? '' : 'lock'} ${e.id === runEl?.id ? 'run' : ''}" aria-selected="${e.id === el.id}" data-el="${e.id}" style="--c:${e.color}" data-tip="${e.name} hệ&#10;${e.desc}${e.open ? (WX[e.id] || '') : `&#10;Chưa mở khóa · lĩnh ngộ bí kíp ${skManualN(e)}/${SK_MANUAL_NEED}`}">
      <img class="px" src="img/el_${e.id}.png" alt=""><span>${e.name.toUpperCase()}</span>${e.open ? (e.id === runEl?.id ? '<small class="run">Kích hoạt</small>' : '') : `<small>${skManualN(e)}/${SK_MANUAL_NEED}</small>${skManualBar(e)}`}</button>`).join('')}</nav>
    <section class="sk2-bar">
      <div class="sk2-pts" data-tip="Điểm kỹ năng&#10;Chỉ dùng cho Chủ động và Bị động (đánh thường không tốn điểm)&#10;Đã nhận ${S.skillPointsTotal} · đã dùng ${S.skillPointsTotal - S.skillPoints}"><span>Điểm</span><b>${S.skillPoints}</b></div>
      <button class="sk-auto-max" data-sk-max="${el.id}" ${!learnable ? 'disabled' : ''} data-tip="Tự cộng tối đa hệ ${el.name} · ưu tiên cảnh giới thấp · dừng khi không đủ điểm hoặc điều kiện">Tự cộng tối đa</button>
      <div class="sk2-grp sk2-run"><span>Kích hoạt</span>${tabBasic ? `<button class="sk2-ico ${tabBasic.id === runBasic?.id ? 'on' : ''}" data-skcard="${tabBasic.id}" data-tip="${tabBasic.name}"><img style="--sk-icon-filter:${skIconStyle(tabBasic)}" src="${skIcon(tabBasic)}" alt="${tabBasic.name}"></button>` : ''}
        ${el.open && !isRun ? `<button class="sk2-activate" data-activate="${el.id}" style="--c:${el.color}" data-tip="Kích hoạt công pháp hệ ${el.name}&#10;Đòn thường đổi sang hệ ${el.name}, bị động hệ ${el.name} phát huy 100%&#10;Bị động các hệ khác (kể cả ${runEl?.name || ''}) chỉ còn ${SK_INACTIVE * 100}%&#10;Đổi tự do, không tốn gì">Kích hoạt ${el.name}</button>` : `<b class="sk2-runname" style="color:${runEl?.color || '#f8b04a'}" data-tip="Công pháp đang kích hoạt&#10;Đòn thường: ${runBasic?.name || ''}&#10;Bị động hệ ${runEl?.name || ''} phát huy 100% · hệ khác ${SK_INACTIVE * 100}%">${runEl?.name || ''} hệ</b>`}</div>
      <div class="sk2-grp"><span>Kỹ năng</span><button class="sk2-ico slot ${act ? 'on' : ''}" data-slot="1" ${act ? 'draggable="true" data-slotsk="' + act.id + '"' : ''} ${act ? `data-sk="${act.id}" data-skcard="${act.id}" data-tip="${act.name}"` : 'data-tip="Ô kỹ năng trống&#10;Nhấp đúp hoặc kéo một kỹ năng chủ động đã lĩnh ngộ vào đây"'}>${act ? `<img style="--sk-icon-filter:${skIconStyle(act)}" src="${skIcon(act)}" alt="">` : '<span class="emp">+</span>'}</button></div>
    </section>
  </div>`;
  // Một cây chung: các nhánh giữ liên kết khi đi qua ranh giới cảnh giới.
  const root = pane.querySelector('.sk2');
  root.classList.add('sk-realms');

  root.insertAdjacentHTML('beforeend', `<section class="sk-path-section"><header class="sk-path-heading"><h3>Đạo lộ ${el.name}</h3><span>${el.open ? `${isRun ? 'Đang kích hoạt' : `Hệ phụ · bị động còn ${SK_INACTIVE * 100}%`} · ${learnable} có thể nâng · Nhấp đúp để trang bị` : `${skManualBar(el)}${skManualHint(el)}`}</span></header><div class="sk3"><div class="sk-path-scroll" aria-label="Cây công pháp theo cảnh giới">${skRealmTree(el)}</div><aside class="sk3-detail" aria-label="Chi tiết kỹ năng" aria-live="polite">${el.open ? skDetailInner(skById(skSel)) : ''}</aside></div></section>`);
  skDrawEdges();
  if (host) host.scrollTop = hostTop;
  if (keep){ pane.scrollTop = keep[0]; pane.querySelectorAll(SCROLLERS).forEach((x, i) => { const k = keep[1][i]; if (k){ x.scrollTop = k[0]; x.scrollLeft = k[1]; } }); }
  skFade = 0;
  liveSkill();
}

/** Cây công pháp dạng bảng: mỗi hàng một cảnh giới, cột Chủ động / Bị động (không còn tọa độ tuyệt đối). Điều kiện tiền đề xem ở bảng chi tiết. */
function skRealmTree(el){
  const list = el.open ? skOfEl(el.id).filter(s => skTree(s) !== 'basic') : [];
  const nodeHtml = s => {
    const st = skState(s), tree = skTree(s), eq = S.skillSlots?.[1] === s.id;
    const sub = st.max ? 'Tối đa' : st.lv ? `Cấp ${st.lv}/${s.maxLv}` : st.st === 'avail' ? 'Có thể lĩnh ngộ' : 'Chưa mở';
    return `<div class="sk3-node"><button class="sk-n ${tree === 'active' ? 'act' : 'pas'} ${st.st} ${s.id === skSel ? 'sel' : ''} ${eq ? 'eq' : ''}" data-sk="${s.id}" data-skcard="${s.id}" data-tip="${s.name}" aria-label="${s.name}, cấp ${st.lv}/${s.maxLv}, ${realmName(s.minRealm)}${st.why.length ? ', ' + st.why.join(', ') : ''}" aria-pressed="${s.id === skSel}" ${tree === 'active' && st.lv > 0 ? 'draggable="true"' : ''}><span class="sk-ic"><img style="--sk-icon-filter:${skIconStyle(s)}" src="${skIcon(s)}" alt="">${st.max ? '<em>MAX</em>' : st.st === 'locked' ? '<i class="lk">▣</i>' : ''}</span><span class="sk3-txt"><span class="sk-nm">${s.name}</span><span class="sk-lvt">${sub}${eq ? ' · Đang dùng' : ''}</span></span></button>${st.max ? '' : `<button class="sk-node-up" data-up="${s.id}" ${st.why.length ? 'disabled' : ''} aria-label="${st.lv ? 'Nâng cấp' : 'Lĩnh ngộ'} ${s.name}, ${st.cost} điểm" data-tip="${st.why.length ? st.why.join('&#10;') : `${st.lv ? 'Nâng cấp' : 'Lĩnh ngộ'} ${s.name} · ${st.cost} điểm`}">+</button>`}</div>`;
  };
  const rows = DATA.realms.map((realm, i) => {
    const tier = list.filter(s => s.minRealm === i);
    const cells = ['active', 'passive'].map(tr => `<div class="sk3-cell">${tier.filter(s => skTree(s) === tr).map(nodeHtml).join('') || '<span class="sk3-none">Chưa có</span>'}</div>`).join('');
    return `<div class="sk3-row ${i > S.realm ? 'future' : ''} ${i === S.realm ? 'current' : ''}" data-realm-band="${i}"><div class="sk3-realm"><b>${realm.name}</b><span>${i === S.realm ? 'Hiện tại · ' : ''}${tier.length ? `${tier.filter(s => skLv(s.id) > 0).length}/${tier.length} đã học` : 'Chưa có bí kíp'}</span></div>${cells}</div>`;
  }).join('');
  return `<div class="sk3-tree" data-el="${el.id}"><svg class="sk3-edges" aria-hidden="true"></svg><div class="sk3-head"><span>Cảnh giới</span><b>Chủ động</b><b>Bị động</b></div>${rows}</div>`;
}

/** Nối kỹ năng tiền đề → kỹ năng sau bằng đường gấp khúc (đo vị trí thật của icon, vẽ lại khi khung đổi kích thước).
 *  on = kỹ năng sau đã học · next = tiền đề đã học, đủ điều kiện lĩnh ngộ · off = còn khóa · x = nối chéo giữa cây Chủ động và Bị động. */
let skEdgeRO = null, skEdgeTree = null;
function skDrawEdges(){
  const tree = document.querySelector('#pane-skill .sk3-tree'), svg = tree?.querySelector('.sk3-edges'); if (!svg) return;
  if (!skEdgeRO && typeof ResizeObserver === 'function') skEdgeRO = new ResizeObserver(() => skDrawEdges());
  if (skEdgeRO && skEdgeTree !== tree){ skEdgeRO.disconnect(); skEdgeRO.observe(tree); skEdgeTree = tree; }
  const box = tree.getBoundingClientRect(); if (!box.width) return;       // tab đang ẩn: vẽ lại khi hiện (ResizeObserver)
  const at = {};
  tree.querySelectorAll('.sk-n[data-sk]').forEach(n => {
    const r = n.querySelector('.sk-ic').getBoundingClientRect();
    at[n.dataset.sk] = {l: r.left - box.left, r: r.right - box.left, t: r.top - box.top, b: r.bottom - box.top, x: (r.left + r.right) / 2 - box.left, y: (r.top + r.bottom) / 2 - box.top};
  });
  let d = '';
  for (const s of skOfEl(tree.dataset.el)){
    if (skTree(s) === 'basic') continue;
    for (const r of s.req){
      const p = skById(r.split(':')[0]), a = p && at[p.id], b = at[s.id]; if (!a || !b) continue;
      const cs = skState(s), ps = skState(p), cls = cs.learned ? 'on' : ps.learned && cs.reqOk ? 'next' : 'off', x = skTree(p) !== skTree(s);
      const path = b.t >= a.b + 6 ? `M${a.x} ${a.b} V${(a.b + b.t) / 2} H${b.x} V${b.t}`               // xuống hàng dưới: gấp khúc giữa hai hàng
        : Math.abs(a.y - b.y) < 24 ? `M${b.x > a.x ? a.r : a.l} ${a.y} H${b.x > a.x ? b.l : b.r}`        // cùng hàng: nối ngang
        : `M${a.x} ${a.y} L${b.x} ${b.y}`;
      d += `<path class="${cls}${x ? ' x' : ''}" d="${path}"/>`;
    }
  }
  svg.setAttribute('width', box.width); svg.setAttribute('height', box.height); svg.innerHTML = d;
}

/** Bảng chi tiết cố định bên phải cây: thay cho việc chỉ xem được qua tooltip. Cập nhật khi chọn kỹ năng khác (không vẽ lại cây để nhấp đúp vẫn hoạt động). */
function skDetailInner(s){
  if (!s) return '<p class="skd-hint">Chọn một kỹ năng trong đạo lộ để xem chi tiết.</p>';
  const el = elOf(s.element), tree = skTree(s), st = skState(s), lv = st.lv, next = Math.min(s.maxLv, lv + 1), isAct = tree === 'active';
  const dmg = l => s.dmgBase ? s.dmgBase + s.dmgPerLv * Math.max(0, l - 1) : 0;
  const pass = skPassive(s, lv), eq = S.skillSlots?.[1] === s.id;
  const upLabel = st.max ? 'Đã tối đa' : st.why.length ? st.why[0] : `${lv ? 'Nâng cấp' : 'Lĩnh ngộ'} · ${st.cost} điểm`;
  return `<div class="skd-hd"><span class="skd-ic"><img style="--sk-icon-filter:${skIconStyle(s)}" src="${skIcon(s)}" alt=""></span><div><h3>${s.name}</h3><p>${SK_TYPE[tree]}${s.category === 'Tuyệt kỹ' ? ' · Tuyệt kỹ' : ''} · hệ ${el.name} · ${realmName(s.minRealm)}</p></div></div>
    <div class="skd-lv"><span>Cấp</span><b>${lv} / ${s.maxLv}</b></div><div class="skd-bar"><i style="width:${Math.round(lv / s.maxLv * 100)}%"></i></div>
    <div class="skd-box">
      ${isAct && s.dmgBase ? `<p class="skd-sec">Sát thương mỗi lần thi triển</p><p class="skd-now"><b>${lv ? dmg(lv) + '% tấn công' : 'Chưa học'}</b>${!st.max ? `<i>→ ${dmg(next)}% ở cấp ${next}</i>` : ''}</p>` : ''}
      ${pass.length ? `<p class="skd-sec">Hiệu quả bị động${skRate(s.element) < 1 ? ` (×${SK_INACTIVE * 100}% · hệ không kích hoạt)` : ''}</p><ul class="skd-pass">${pass.map(([n, v, nx]) => `<li>${n} <b>+${pct1(v)}</b>${!st.max ? `<i>→ +${pct1(nx)}</i>` : ''}</li>`).join('')}</ul>` : ''}
      <p class="skd-eff">“${s.effect}”</p>
      ${skSecondaryHtml(s, lv, next, 'skd-eff')}
    </div>
    ${st.max ? '' : `<p class="skd-sec">${lv ? `Nâng cấp Lv. ${lv} → ${next}` : 'Yêu cầu lĩnh ngộ'}</p><ul class="skd-reqs">${st.reqs.map(r => `<li class="${r.ok ? 'ok' : 'no'}"><b aria-hidden="true">${r.ok ? '✓' : '✗'}</b>${r.t}</li>`).join('')}</ul>`}
    ${st.max ? '' : `<button class="skd-up" data-up="${s.id}" ${st.why.length ? 'disabled' : ''}>${upLabel}</button>`}
    ${isAct && lv > 0 ? (eq ? '<button class="skd-eq" data-unslot="1">Tháo khỏi ô kỹ năng</button>' : `<button class="skd-eq" data-equip-sk="${s.id}">Trang bị vào ô kỹ năng</button>`) : ''}`;
}


/** Thẻ tooltip của kỹ năng: toàn bộ thông tin (không có animation xem trước, không có nút). */
function skTipHtml(s){
  if (!s) return '';
  const el = elOf(s.element), tree = skTree(s), st = skState(s), lv = st.lv, next = Math.min(s.maxLv, lv + 1);
  const dmg = l => s.dmgBase ? s.dmgBase + s.dmgPerLv * Math.max(0, l - 1) : 0;
  const pass = skPassive(s, lv);
  const isBasic = tree === 'basic';
  return `<div class="sk-card sk-tipcard">
      <div class="sk-hd"><img style="--sk-icon-filter:${el.open ? skIconStyle(s) : 'none'}" src="${el.open ? skIcon(s) : `img/el_${el.id}.png`}" alt=""><div><p class="nm">${s.name}</p><p class="sub"><span style="color:${SK_CAT[s.category]}">${SK_TYPE[tree]}${s.category === 'Tuyệt kỹ' ? ' · Tuyệt kỹ' : ''}</span> · ${el.name} hệ</p></div></div>
      <dl class="sk-dl">
        <dt>Loại</dt><dd>${SK_TYPE[tree]}${s.category === 'Tuyệt kỹ' ? ' (tối thượng)' : ''}</dd>
        <dt>Hệ</dt><dd>${el.name}</dd>
        ${isBasic ? '' : `<dt>Cấp</dt><dd>${lv} / ${s.maxLv}</dd><dt>Cảnh giới</dt><dd class="${S.realm < s.minRealm ? 'bad' : ''}">${realmName(s.minRealm)}</dd>`}
        ${isBasic ? `<dt>Thi triển</dt><dd>Mỗi lượt</dd>` : ''}
        ${s.dmgBase ? `<dt>Sát thương</dt><dd>${isBasic ? s.dmgBase : dmg(Math.max(1, lv))}% tấn công</dd>` : ''}
        ${isBasic && s.crit ? `<dt>Chí mạng</dt><dd>+${s.crit}%</dd>` : ''}
      </dl>
      <p class="sk-eff">“${s.effect}”</p>
      ${s.element !== skActive() && (s.burnPct > 0 || s.monAtkDown > 0) ? '<p class="sk-act">Hiệu ứng xấu bị động đã vô hiệu: cần kích hoạt công pháp cùng hệ.</p>' : ''}
      ${s.id === 'hoa_cau' ? `<p class="sk-note">Biến thể theo cảnh giới: <b>${HC_TIER_NAME[Math.min(2, S.realm)]}</b></p>` : ''}
      ${pass.length ? `<p class="sk-sec">Hiệu quả bị động${skRate(s.element) < 1 ? ` <i class="sk-half">(×${SK_INACTIVE * 100}% · hệ không kích hoạt)</i>` : ''}</p><ul class="sk-pass">${pass.map(([n, v, nx]) => `<li>${n} <b>+${pct1(v)}</b>${!st.max ? `<i>→ +${pct1(nx)}</i>` : ''}</li>`).join('')}</ul>` : ''}
      ${!isBasic && lv > 0 && tree === 'active' ? `<p class="sk-act">Trong trận: mỗi lần thi triển ${dmg(lv)}% tấn công${!st.max && dmg(next) !== dmg(lv) ? ` (Lv. ${next}: ${dmg(next)}%)` : ''}.</p>` : ''}
      ${isBasic ? '' : skSecondaryHtml(s, lv, next, 'sk-act')}
      ${!isBasic && !st.max ? `<p class="sk-sec">${lv ? `Nâng cấp Lv. ${lv} → ${next}` : 'Yêu cầu lĩnh ngộ'}</p>
        <ul class="sk-reqs">${st.reqs.map(r => `<li class="${r.ok ? 'ok' : 'no'}">${r.ok ? '✓' : '✗'} ${r.t}</li>`).join('')}</ul>` : ''}
      ${isBasic ? `<p class="sk-note">${skBasicId() === s.id ? 'Đang dùng làm đòn đánh thường.' : `Kích hoạt công pháp hệ ${el.name} để dùng làm đòn đánh thường.`}</p>` : ''}
      ${tree === 'active' && lv > 0 ? `<p class="sk-note">${S.skillSlots?.[1] === s.id ? 'Đang dùng trong trận · nhấp đúp, chuột phải hoặc kéo ra ngoài để tháo.' : 'Nhấp đúp, chuột phải hoặc kéo vào ô Kỹ năng để dùng trong trận.'}</p>` : ''}
    </div>`;
}
function liveSkill(){
  const q = document.querySelector('#pane-skill .skq'); if (q && S) setQiDisplay(q, qiNow(), S.qiReq);
}

// ---- Hỏa hệ: animation 8 khung cắt từ bảng thiết kế (img/fx_hoa_skills.png, mỗi khung 124×64; sinh lại: tools/cut_skills.py) ----
const SK_FX = {src: 'img/fx_hoa_skills.png', fw: 124, fh: 64, bg: '#0c1019', dur: [.3, .25, .25, .25, .35, .3, .3, .3], rest: .6};
const SK_FX_ROW = {liet_diem: 2, hoa_long: 3, phan_thien: 4, xich_diem_thien: 5, than_hoa: 4, hu_khong_hoa: 5, hoa_thuan: 6, hoa_giap: 7};
/** Phát 8 khung của chiêu theo nhịp thiết kế, chuyển khung mờ dần cho mượt. */
function skFlip(g, now, s){
  const img = skImg(SK_FX.src), row = SK_FX_ROW[s.id], D = SK_FX.dur, total = D.reduce((a, b) => a + b, 0) + SK_FX.rest;
  g.fillStyle = SK_FX.bg; g.fillRect(0, 0, 120, 60);
  if (!img) return;
  let e = (now / 1000) % total, i = 0;
  while (i < 7 && e >= D[i]){ e -= D[i]; i++; }
  const rest = i === 7 && e >= D[7], k = rest ? 1 : e / D[i];
  const w = 60 * SK_FX.fw / SK_FX.fh, x = (120 - w) / 2;
  const draw = (f, a) => { g.globalAlpha = a; g.drawImage(img, f * SK_FX.fw, row * SK_FX.fh, SK_FX.fw, SK_FX.fh, x, 0, w, 60); };
  g.imageSmoothingEnabled = true; g.imageSmoothingQuality = 'high';
  if (rest){ draw(7, Math.max(0, 1 - (e - D[7]) / SK_FX.rest)); }
  else { draw(i, 1); if (i < 7 && k > .7) draw(i + 1, (k - .7) / .3); }
  g.globalAlpha = 1; g.imageSmoothingEnabled = false;
  drawSkinPreviewActor(g,skinActorAction(s),rest ? 0 : Math.min(1,(i+k)/7),26,55,46,()=>{
    const hero=skImg(skinArt('hero').replace('.png','_48.png'));if(hero)g.drawImage(hero,2,9);
  });
}
/** Kỹ năng bị động: không có animation chiêu, chỉ icon phát sáng và tàn lửa bay lên. */
function skPassiveFx(g, now, s){
  const t = now / 1000, img = skImg(skIcon(s));
  g.fillStyle = SK_FX.bg; g.fillRect(0, 0, 120, 60);
  const pulse = .5 + .5 * Math.sin(t * 2.4);
  const gr = g.createRadialGradient(60, 30, 4, 60, 30, 30);
  const wet = s.element === 'thuy';
  gr.addColorStop(0, wet ? `rgba(70,160,255,${.35 + .25 * pulse})` : `rgba(255,140,40,${.35 + .25 * pulse})`); gr.addColorStop(1, wet ? 'rgba(40,110,230,0)' : 'rgba(255,90,30,0)');
  g.fillStyle = gr; g.fillRect(0, 0, 120, 60);
  for (let i = 0; i < 14; i++){
    const h = Math.sin(i * 91.7) * 1e4 % 1, p = (t * .35 + Math.abs(h)) % 1;
    g.globalAlpha = 1 - p; g.fillStyle = i % 3 ? '#f08a2a' : '#f8d25a';
    g.fillRect(60 + Math.sin(i * 2.3) * 26 + Math.sin(t * 2 + i) * 2, 56 - p * 50, .75, .75);
  }
  g.globalAlpha = 1;
  if (img){ g.imageSmoothingEnabled = true; g.imageSmoothingQuality = 'high'; const d = 40 + 2 * pulse; g.save(); g.filter = skIconStyle(s); g.drawImage(img, 60 - d / 2, 30 - d / 2, d, d); g.restore(); g.imageSmoothingEnabled = false; }
}
/** Xem trước Hỏa Cầu: nhân vật + hiệu ứng cắt nguyên từ bản thiết kế (img/hoa_cau_ref.png), đúng nhịp 8 pha + nghỉ.
 *  Canvas xem trước chạy ở độ phân giải ×HC_RES để giữ nét ảnh gốc; toạ độ vẫn theo lưới logic 120×60. */
const HC_RES = 4;
// khung (168×158): 0 chuẩn bị · 1 tụ hỏa · 2 hình thành · 3 phóng · 4 cầu bay · 5 nổ · 6 tàn lửa · 7 tư thế phóng không có cầu
// feet: điểm giữa bàn chân · fire: tâm lửa/cầu/nổ (px trong khung). Sinh lại: python tools/cut_ref.py tools/hoa_cau_design.png wwwroot/img
const HC_REF = {src: 'img/hoa_cau_ref.png', fw: 168, fh: 158,
  feet: [[76, 153], [70, 150], [38, 148], [33, 146], null, null, null, [33, 146]],
  fire: [null, [111, 80], [126, 82], [144, 76], [143, 75], [81, 94], [83, 83], null],
  scale: [1, 1.107, 1.069, 1.204, 1, 1, 1, 1.204]};             // các thẻ trong bản thiết kế vẽ nhân vật to nhỏ khác nhau → chuẩn hoá chiều cao
const HC_FX_SCALE = [.8, 1, 1.25];                               // cỡ cầu / vụ nổ theo biến thể
function hcRef(g, img, i, a, px, py, k, alpha = 1){              // vẽ khung i sao cho mốc a của khung nằm tại (px, py)
  const {fw, fh} = HC_REF;
  g.globalAlpha = Math.max(0, Math.min(1, alpha));
  g.drawImage(img, i * fw, 0, fw, fh, px - a[0] * k, py - a[1] * k, fw * k, fh * k);
  g.globalAlpha = 1;
}
function hcPreview(g, now, hero, mon, P){
  const ref = skImg(skinArt('heroCast') || HC_REF.src), wolf = skImg('img/quai_yeu_lang.png') || mon, tier = Math.min(2, S.realm), t = now / 1000;   // đòn thường: biến thể theo cảnh giới
  
  const total = HC.phases.reduce((a, p) => a + p[1], 0) + HC.rest, e = t % total, ph = hcAt(e);
  const name = ph ? ph.name : 'rest', k = ph ? ph.k : 0, ease = x => x * x * (3 - 2 * x);
  const K = .38, fxK = K * HC_FX_SCALE[tier], footX = 22, ground = 52.5;
  const W = wolf === mon ? [48, 48, 72, 6] : [50, 50 * wolf.naturalHeight / wolf.naturalWidth];   // [rộng, cao, x, y] của quái
  if (W.length === 2) W.push(68, ground - W[1]);
  const tx = W[2] + W[0] * .4, ty = W[3] + W[1] * .5;
  g.imageSmoothingEnabled = true; g.imageSmoothingQuality = 'high';
  const shake = name === 'hit' && k < .6 ? (tier + 1) * .35 * (Math.floor(t * 30) % 2 ? 1 : -1) : 0;
  g.save(); g.translate(shake, 0);

  // quái: chớp sáng + bị đẩy lùi khi trúng
  const mdx = name === 'hit' ? 2.5 * Math.min(1, k * 3) : name === 'fade' ? 2.5 * (1 - k) : 0;
  if (wolf){
    g.drawImage(wolf, W[2] + mdx, W[3], W[0], W[1]);
    if (name === 'hit' && k < .5){ g.globalAlpha = .7 - k; g.drawImage(hcFlash(wolf), W[2] + mdx, W[3], W[0], W[1]); g.globalAlpha = 1; }
  }
  if (!ref){ g.restore(); return; }
  const fireAt = i => { const q = K * HC_REF.scale[i]; return [footX + (HC_REF.fire[i][0] - HC_REF.feet[i][0]) * q, ground + (HC_REF.fire[i][1] - HC_REF.feet[i][1]) * q]; };

  // tu sĩ (lửa trên tay nằm sẵn trong khung tư thế)
  const pose = {prep: 0, ignite: 1, form: 2, launch: 3, fly: k < .6 ? 7 : 0}[name] ?? 0;
  drawSkinPreviewActor(g,'cast',({prep:0,ignite:.34,form:.5,launch:.8,fly:.99}[name] ?? 0),footX,ground,57,()=>
    hcRef(g, ref, pose, HC_REF.feet[pose], footX, ground, K * HC_REF.scale[pose]));
  if (name === 'prep'){                                          // linh khí tụ về lòng bàn tay
    const hx = footX + 14, hy = ground - 21;
    for (let i = 0; i < 8; i++){ const a = i / 8 * Math.PI * 2 + t * 4, r = 14 * (1 - k) + 2; P(hx + Math.cos(a) * r, hy + Math.sin(a) * r * .8, i % 2 ? '#6fe0e0' : '#f8d25a', .35 + .5 * k); }
  }
  if (name === 'fly'){                                           // quả cầu rời tay bay tới quái
    const [x0, y0] = fireAt(3), kk = ease(k) * .3 + k * .7;
    const x = x0 + (tx - 4 - x0) * kk, y = y0 + (ty - y0) * kk + Math.sin(t * 25) * .3;
    hcRef(g, ref, 4, HC_REF.fire[4], x, y, fxK);
  } else if (name === 'hit'){                                    // va chạm: vụ nổ bung ra
    hcRef(g, ref, 5, HC_REF.fire[5], tx, ty, fxK * (.45 + .55 * ease(Math.min(1, k * 1.4))) * .85);
  } else if (name === 'fade'){                                   // tan biến: nổ mờ dần, tàn lửa hiện ra
    hcRef(g, ref, 5, HC_REF.fire[5], tx, ty, fxK * .85 * (1 + .08 * k), 1 - k);
    hcRef(g, ref, 6, HC_REF.fire[6], tx, ty, fxK, k);
  } else if (name === 'end'){                                    // kết thúc: tàn lửa rơi và tắt
    hcRef(g, ref, 6, HC_REF.fire[6], tx, ty + 3 * k, fxK, 1 - k);
  }
  g.restore(); g.globalAlpha = 1; g.imageSmoothingEnabled = false;
}
