using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shoko.Server.API.Annotations;

namespace Shoko.Server.API.v3.Controllers;

/// <summary>
/// Serves a small self-contained page for picking the identity of a managed
/// folder by hand: searching AniDB or TMDB, previewing the episode mapping and
/// confirming or resetting it.
/// </summary>
/// <remarks>
/// The page is plain HTML and JavaScript and calls the regular API, so it keeps
/// working whatever the Web UI looks like, and it needs no build step. The API
/// key is entered once and kept in the browser.
/// </remarks>
[ApiController]
[Route("/api/v{version:apiVersion}/ImportWizard")]
[ApiV3]
public class ImportWizardController : ControllerBase
{
    /// <summary>
    /// The import wizard page.
    /// </summary>
    [AllowAnonymous]
    [HttpGet]
    public IActionResult GetWizard() => Content(WizardHtml, "text/html; charset=utf-8");

    private const string WizardHtml = """
<!doctype html>
<html lang="zh">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Shoko 导入向导</title>
<style>
  :root { color-scheme: dark; }
  body { margin: 0; font: 14px/1.5 system-ui, "Segoe UI", sans-serif; background: #1e222a; color: #cfd8e3; }
  header { padding: 14px 20px; background: #262b34; border-bottom: 1px solid #333a45; display: flex; gap: 12px; align-items: center; }
  h1 { font-size: 16px; margin: 0; font-weight: 600; }
  main { padding: 20px; max-width: 1100px; margin: 0 auto; }
  input, select, button { font: inherit; color: inherit; background: #2b313c; border: 1px solid #3a4250; border-radius: 6px; padding: 6px 10px; }
  button { cursor: pointer; }
  button.primary { background: #2f6fd0; border-color: #2f6fd0; color: #fff; }
  button.danger { background: #7a2f2f; border-color: #7a2f2f; color: #fff; }
  button:disabled { opacity: .5; cursor: not-allowed; }
  table { width: 100%; border-collapse: collapse; }
  th, td { text-align: left; padding: 6px 8px; border-bottom: 1px solid #333a45; }
  .panel { background: #262b34; border: 1px solid #333a45; border-radius: 8px; padding: 14px; margin-top: 16px; }
  .row { display: flex; gap: 10px; align-items: center; flex-wrap: wrap; margin: 8px 0; }
  .muted { opacity: .65; }
  .list { max-height: 240px; overflow: auto; border: 1px solid #333a45; border-radius: 6px; }
  .list div { padding: 6px 10px; border-bottom: 1px solid #2e3540; cursor: pointer; }
  .list div:hover { background: #2f3642; }
  .list div.on { background: #2f6fd0; color: #fff; }
  .tag { display: inline-block; padding: 1px 8px; border-radius: 10px; background: #333a45; font-size: 12px; }
  .ok { color: #7bd88f; } .bad { color: #e06c75; }
  .grid { display: grid; grid-template-columns: 1fr 1fr; gap: 16px; }
  @media (max-width: 800px) { .grid { grid-template-columns: 1fr; } }
</style>
</head>
<body>
<header>
  <h1>Shoko 导入向导</h1>
  <span class="muted">选择文件夹 → 确定身份（一次锁定） → 预览 → 确认</span>
</header>
<main>
  <div class="panel" id="keyPanel">
    <div class="row">
      <label>API Key</label>
      <input id="key" style="flex:1" placeholder="在 WebUI / 设置里生成的 apikey">
      <button onclick="saveKey()">保存</button>
      <span id="keyState" class="muted"></span>
    </div>
  </div>

  <div class="panel" id="folderPanel">
    <div class="row"><strong>托管文件夹</strong><button onclick="loadFolders()">刷新</button></div>
    <table>
      <thead><tr><th>ID</th><th>名称</th><th>路径</th><th>身份状态</th><th></th></tr></thead>
      <tbody id="folders"></tbody>
    </table>
  </div>

  <div class="panel" id="editor" style="display:none">
    <div class="row">
      <strong id="edTitle"></strong>
      <span id="edState" class="tag"></span>
    </div>
    <div class="row">
      <label><input type="radio" name="src" value="0" checked onchange="switchSource()"> AniDB 身份</label>
      <label><input type="radio" name="src" value="1" onchange="switchSource()"> TMDB 身份</label>
    </div>

    <div id="anidbPane">
      <div class="row">
        <input id="anidbQuery" placeholder="搜索 AniDB 番剧（标题或 ID）" style="flex:1">
        <button onclick="searchAniDB()">搜索</button>
      </div>
      <div class="row"><div class="list" id="anidbList" style="flex:1"></div></div>
      <div class="row"><button class="primary" onclick="confirmAniDB()">用这个 AniDB 番剧确定身份</button></div>
    </div>

    <div id="tmdbPane" style="display:none">
      <div class="grid">
        <div>
          <div class="row">
            <input id="tmdbQuery" placeholder="搜索 TMDB show，或直接填 show ID" style="flex:1">
            <button onclick="searchTMDB()">搜索 / 查找</button>
          </div>
          <div class="list" id="tmdbList" style="min-height:120px"></div>
        </div>
        <div>
          <div class="row">
            <input id="animeQuery" placeholder="添加 AniDB 番剧（按播放顺序）" style="flex:1">
            <button onclick="searchAnimeForMap()">搜索</button>
          </div>
          <div class="list" id="animeList" style="min-height:120px"></div>
          <div class="row muted">已选顺序：<span id="pickedAnime"></span></div>
        </div>
      </div>
      <div class="row">
        <button onclick="previewTMDB()">预览映射</button>
        <button class="primary" id="confirmTmdbBtn" onclick="confirmTMDB()">确认 TMDB 身份</button>
      </div>
      <div class="row muted" id="previewHint"></div>
      <div class="list" id="preview" style="max-height:300px"></div>
    </div>

    <div class="row" id="pickRow" style="display:none">
      <button class="primary" onclick="usePicked()">使用此身份</button>
      <span class="muted">保存文件夹后会应用这个身份</span>
    </div>

    <div class="row" style="margin-top:14px">
      <button class="danger" id="resetBtn" onclick="resetIdentity()">重置身份（删除该剧集与分集，文件只解绑）</button>
      <span id="msg"></span>
    </div>
  </div>
</main>
<script>
const state = { folder: null, picked: [], tmdbShow: null, preview: null, anidbAnime: null };

function key() {
  // The key can be handed over in the URL fragment by the dialog that opens this page.
  try {
    const fromHash = new URLSearchParams(location.hash.replace(/^#/, ''));
    if (fromHash.get('key')) return fromHash.get('key');
  } catch (e) { /* ignore */ }

  const direct = localStorage.getItem('shokoApiKey');
  if (direct) return direct;

  // The Web UI keeps its session in localStorage under `apiSession`; older
  // builds also mirror the whole state into sessionStorage.
  const blobs = [
    localStorage.getItem('apiSession'),
    sessionStorage.getItem('state'),
    localStorage.getItem('state'),
  ];
  for (const blob of blobs) {
    if (!blob) continue;
    try {
      const parsed = JSON.parse(blob);
      const value = parsed.apikey || (parsed.apiSession && parsed.apiSession.apikey);
      if (value) return value;
    } catch (e) { /* ignore */ }
  }
  return '';
}
function saveKey() { localStorage.setItem('shokoApiKey', document.getElementById('key').value.trim()); document.getElementById('keyState').textContent = '已保存'; loadFolders(); }
function api(path, opts = {}) {
  const headers = Object.assign({ apikey: key(), accept: 'application/json' }, opts.headers || {});
  if (opts.body) headers['Content-Type'] = 'application/json';
  return fetch('/api/v3' + path, Object.assign({}, opts, { headers })).then(async r => {
    const text = await r.text();
    let data = null; try { data = text ? JSON.parse(text) : null; } catch (e) { data = text; }
    if (!r.ok) throw new Error((data && (data.Detail || data.Title || data.Message)) || ('HTTP ' + r.status));
    return data;
  });
}
function msg(t, bad) { const m = document.getElementById('msg'); m.textContent = t; m.className = bad ? 'bad' : 'ok'; }
function esc(s) { return String(s == null ? '' : s).replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c])); }
const stateName = s => s === 2 ? '已确认' : s === 1 ? '待定' : '沿用旧行为';

function loadFolders() {
  if (!key()) return;
  api('/ImportFolder').then(list => {
    document.getElementById('folders').innerHTML = list.map(f => `<tr>
      <td>${f.ID}</td><td>${esc(f.Name)}</td><td class="muted">${esc(f.Path)}</td>
      <td><span class="tag">${stateName(f.IdentityState)}</span> ${f.IdentityProviderID ? ('<span class="muted">#' + f.IdentityProviderID + '</span>') : ''}</td>
      <td><button onclick="edit(${f.ID})">选择身份</button></td></tr>`).join('');
  }).catch(e => msg(e.message, true));
}
function edit(id) {
  state.folder = id; state.picked = []; state.tmdbShow = null; state.preview = null; state.anidbAnime = null;
  document.getElementById('editor').style.display = 'block';
  document.getElementById('edTitle').textContent = id > 0 ? ('文件夹 #' + id) : '选择身份';
  document.getElementById('anidbList').innerHTML = ''; document.getElementById('tmdbList').innerHTML = '';
  document.getElementById('animeList').innerHTML = ''; document.getElementById('preview').innerHTML = '';
  document.getElementById('pickedAnime').textContent = '';
  document.getElementById('msg').textContent = '';
  if (id > 0) api('/ImportFolder/' + id).then(f => { document.getElementById('edState').textContent = stateName(f.IdentityState); });
}

// Picks an identity and hands it back to the dialog that opened this page.
function usePicked() {
  const src = Number(document.querySelector('input[name=src]:checked').value);
  if (src === 0) {
    if (!state.anidbAnime) return msg('先选一个 AniDB 番剧', true);
    window.parent.postMessage({ type: 'shoko-identity-pick', source: 0, providerId: state.anidbAnime, animeIds: [], label: 'AniDB #' + state.anidbAnime }, '*');
    return;
  }
  if (!state.tmdbShow) return msg('先选 TMDB show', true);
  if (!state.picked.length) return msg('先按顺序添加 AniDB 番剧', true);
  window.parent.postMessage({ type: 'shoko-identity-pick', source: 1, providerId: state.tmdbShow, animeIds: state.picked, label: 'TMDB #' + state.tmdbShow }, '*');
}
function switchSource() {
  const src = document.querySelector('input[name=src]:checked').value;
  document.getElementById('anidbPane').style.display = src === '0' ? '' : 'none';
  document.getElementById('tmdbPane').style.display = src === '1' ? '' : 'none';
}
async function searchAniDB() {
  const q = document.getElementById('anidbQuery').value.trim();
  if (!q) return;
  try {
    const r = await api('/Series/AniDB/Search?query=' + encodeURIComponent(q) + '&pageSize=20&local=true');
    document.getElementById('anidbList').innerHTML = r.List.map(a => `<div onclick="pickAniDB(${a.ID}, this)">
      <strong>${a.ID}</strong> ${esc(a.Title)} <span class="muted">${a.EpisodeCount || ''} 集</span></div>`).join('') || '<div class="muted">没有结果</div>';
  } catch (e) { msg(e.message, true); }
}
function pickAniDB(id, el) {
  state.anidbAnime = id;
  [...document.getElementById('anidbList').children].forEach(c => c.classList.remove('on'));
  el.classList.add('on');
}
async function confirmAniDB() {
  if (!state.anidbAnime) return msg('先选一个 AniDB 番剧', true);
  if (!confirm('身份确定后不可更改，继续？')) return;
  try {
    await api('/ImportFolder/' + state.folder + '/Identity/AniDB', { method: 'POST', body: JSON.stringify({ AniDBAnimeID: state.anidbAnime }) });
    msg('已确认 AniDB 身份'); loadFolders();
  } catch (e) { msg(e.message, true); }
}
async function searchTMDB() {
  const q = document.getElementById('tmdbQuery').value.trim();
  if (!q) return;
  try {
    if (/^\d+$/.test(q)) {
      state.tmdbShow = Number(q);
      document.getElementById('tmdbList').innerHTML = `<div class="on">已选择 TMDB show #${q}</div>`;
      return;
    }
    const r = await api('/Tmdb/Show/Online/Search?query=' + encodeURIComponent(q) + '&pageSize=10');
    document.getElementById('tmdbList').innerHTML = r.List.map(s => `<div onclick="pickTMDB(${s.ID}, this)">
      <strong>${s.ID}</strong> ${esc(s.Title)} <span class="muted">${s.Year || ''}</span></div>`).join('') || '<div class="muted">没有结果（需要先在设置里配好 TMDB API Key）</div>';
  } catch (e) { msg(e.message, true); }
}
function pickTMDB(id, el) {
  state.tmdbShow = id;
  [...document.getElementById('tmdbList').children].forEach(c => c.classList.remove('on'));
  el.classList.add('on');
}
async function searchAnimeForMap() {
  const q = document.getElementById('animeQuery').value.trim();
  if (!q) return;
  try {
    const r = await api('/Series/AniDB/Search?query=' + encodeURIComponent(q) + '&pageSize=20&local=true');
    document.getElementById('animeList').innerHTML = r.List.map(a => `<div onclick="addAnime(${a.ID}, this)">
      <strong>${a.ID}</strong> ${esc(a.Title)} <span class="muted">${a.EpisodeCount || ''} 集</span></div>`).join('') || '<div class="muted">没有结果</div>';
  } catch (e) { msg(e.message, true); }
}
function addAnime(id, el) {
  if (!state.picked.includes(id)) state.picked.push(id);
  document.getElementById('pickedAnime').textContent = state.picked.join(' → ');
  el.classList.add('on');
}
async function previewTMDB() {
  if (!state.tmdbShow) return msg('先选 TMDB show', true);
  if (!state.picked.length) return msg('先按顺序添加 AniDB 番剧', true);
  try {
    const path = state.folder > 0 ? ('/ImportFolder/' + state.folder + '/Identity/Preview') : '/ImportFolder/Identity/Preview';
    const p = await api(path, { method: 'POST', body: JSON.stringify({ TmdbShowID: state.tmdbShow, AniDBAnimeIDs: state.picked }) });
    state.preview = p;
    document.getElementById('previewHint').textContent = `TMDB ${p.TmdbEpisodeCount} 集 / AniDB ${p.AniDBEpisodeCount} 集，可映射 ${p.Rows.length} 集`;
    document.getElementById('preview').innerHTML = p.Rows.map(r => `<div>#${r.AbsoluteNumber} ← S${r.SeasonNumber}E${r.EpisodeNumber} / AniDB ${r.AniDBAnimeID}-${r.AniDBEpisodeNumber}</div>`).join('');
  } catch (e) { msg(e.message, true); }
}
async function confirmTMDB() {
  if (!state.preview) return msg('先预览映射', true);
  if (!confirm(`将创建 ${state.preview.Rows.length} 集，身份确定后不可更改，继续？`)) return;
  try {
    await api('/ImportFolder/' + state.folder + '/Identity', { method: 'POST', body: JSON.stringify({ TmdbShowID: state.tmdbShow, AniDBAnimeIDs: state.picked }) });
    msg('已确认 TMDB 身份'); loadFolders();
  } catch (e) { msg(e.message, true); }
}
async function resetIdentity() {
  if (!confirm('删除该文件夹身份创建的剧集与分集？文件本身不会被删除。')) return;
  try {
    await api('/ImportFolder/' + state.folder + '/Identity', { method: 'DELETE' });
    msg('已重置'); loadFolders();
  } catch (e) { msg(e.message, true); }
}
document.getElementById('key').value = key();
const wizardParams = new URLSearchParams(location.search);
if (wizardParams.get('embed') === '1') {
  const header = document.querySelector('header');
  if (header) header.style.display = 'none';
  document.querySelector('main').style.padding = '12px';
  // Keep the key field visible when there is no session to reuse.
  if (key()) document.getElementById('keyPanel').style.display = 'none';
}
const pickMode = wizardParams.get('mode') === 'pick';
if (pickMode) {
  document.getElementById('folderPanel').style.display = 'none';
  document.getElementById('pickRow').style.display = 'flex';
  document.getElementById('confirmTmdbBtn').style.display = 'none';
  document.getElementById('resetBtn').style.display = 'none';
  document.getElementById('edState').style.display = 'none';
}
const preselectFolder = Number(wizardParams.get('folder') || 0);
if (key()) {
  document.getElementById('keyState').textContent = '已保存';
  loadFolders();
  if (pickMode || preselectFolder > 0) edit(preselectFolder);
} else if (pickMode) {
  // Still show the picker so the page is never blank, and explain the problem.
  edit(preselectFolder);
  msg('没有读取到登录凭据，请先在 WebUI 登录，或在上面填入 API Key。', true);
}
</script>
</body>
</html>
""";
}
