window.addEventListener("error", function (e) { try { if (window.chrome && chrome.webview) chrome.webview.postMessage("jserr:" + e.message + " @" + (e.lineno||0)); } catch (x) {} });
/* MMRecorder 前端：状态渲染 + 保存表单 + toast + 启动 loading */
(function () {
  'use strict';

  var wv = window.chrome && window.chrome.webview ? window.chrome.webview : null;

  function post(msg) { try { if (wv) wv.postMessage(msg); } catch (e) { } }
  function $(id) { return document.getElementById(id); }

  // ---------- 启动 loading ----------
  var bootText = $('boot-text');
  var target = 'LOADING';
  var glyphs = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789#%&*+=<>/';
  var step = 0;
  var timer = setInterval(function () {
    step++;
    var reveal = Math.floor(step / 2);
    if (reveal > target.length) reveal = target.length;
    var s = '';
    for (var i = 0; i < target.length; i++) {
      s += i < reveal ? target[i] : glyphs[Math.floor(Math.random() * glyphs.length)];
    }
    if (bootText) bootText.textContent = s + ' █';
  }, 70);
  setTimeout(function () {
    clearInterval(timer);
    var boot = $('boot');
    if (boot) boot.classList.add('is-off');
  }, 1100);

  // ---------- toast ----------
  var toastTimer = null;
  function showToast(text, kind) {
    var t = $('toast');
    if (!t) return;
    t.textContent = text || '';
    t.className = 'rdr-toast' + (kind === 'ok' ? ' is-ok' : (kind === 'err' ? ' is-err' : ''));
    t.hidden = !text;
    if (toastTimer) clearTimeout(toastTimer);
    if (text) toastTimer = setTimeout(function () { t.hidden = true; }, 4000);
  }

  // ---------- 窗口按钮 / 拖拽 ----------
  document.querySelectorAll('[data-cmd]').forEach(function (b) {
    b.addEventListener('click', function () { post(b.dataset.cmd); });
  });
  var bar = $('titlebar');
  if (bar) bar.addEventListener('mousedown', function (e) {
    if (e.target.closest('button')) return;
    post('drag');
  });

  // ---------- 录制开关 ----------
  var toggle = $('toggle');
  if (toggle) toggle.addEventListener('click', function () { post('toggle'); });

  document.addEventListener('keydown', function (e) {
    if (e.key === 'F9' || e.key === 'F10') {
      var m = $('name-modal');
      if (m && !m.hidden) return;
      e.preventDefault();
      post('toggle');
    }
  });

  // ---------- 模块切换 ----------
  var currentTab = 'record';
  function switchTab(name) {
    currentTab = name;
    document.querySelectorAll('.rdr-tab-btn').forEach(function (b) {
      b.classList.toggle('is-on', b.dataset.tab === name);
    });
    var rec = $('tab-record'), sh = $('tab-shots');
    if (rec) rec.hidden = name !== 'record';
    if (sh) sh.hidden = name !== 'shots';
    if (name === 'shots') post('scan');
  }

  document.querySelectorAll('.rdr-tab-btn').forEach(function (b) {
    b.addEventListener('click', function () { switchTab(b.dataset.tab); });
  });

  var refresh = $('shots-refresh');
  if (refresh) refresh.addEventListener('click', function () { post('scan'); });

  // ---------- 脚本截图清单 ----------
  function renderCatalog(list) {
    var box = $('shot-list');
    if (!box) return;
    if (!list || !list.length) {
      box.innerHTML = '<p class="rdr-shots-empty">scripts 里没有需要截图的脚本<br>（脚本里要带 <code>find</code> 步骤）</p>';
      return;
    }
    // 按脚本分组
    var groups = {};
    var order = [];
    list.forEach(function (it) {
      if (!groups[it.script]) { groups[it.script] = { name: it.name, folder: it.folder, items: [] }; order.push(it.script); }
      groups[it.script].items.push(it);
    });

    var html = '';
    order.forEach(function (sid) {
      var g = groups[sid];
      html += '<div class="rdr-script-group">';
      html += '<div class="rdr-script-title"><b>' + escHtml(g.name || sid) + '</b><span>' + escHtml(sid) + '</span></div>';
      g.items.forEach(function (it) {
        var have = !!it.exists;
        html += '<div class="rdr-shot-row" data-script="' + escAttr(it.script) + '" data-tpl="' + escAttr(it.tpl) + '">';
        html += '<div class="rdr-shot-main"><b>' + escHtml(it.desc || it.tpl) + '</b>';
        html += '<small>' + escHtml(it.tpl) + '.png' + (it.region ? ' · 区域 ' + escHtml(it.region) : '') + '</small></div>';
        html += '<span class="rdr-shot-state ' + (have ? 'have' : 'miss') + '">' + (have ? '已截图' : '未截图') + '</span>';
        html += '<button class="rdr-shot-btn ' + (have ? 're' : '') + '" type="button">' + (have ? '重新截图' : '截图') + '</button>';
        html += '</div>';
      });
      html += '</div>';
    });
    box.innerHTML = html;

    box.querySelectorAll('.rdr-shot-btn').forEach(function (btn) {
      btn.addEventListener('click', function () {
        var row = btn.closest('.rdr-shot-row');
        if (!row) return;
        post('shoot:' + row.dataset.script + '|' + row.dataset.tpl);
      });
    });
  }

  function escHtml(s) {
    return String(s == null ? '' : s).replace(/[&<>"]/g, function (c) {
      return ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c];
    });
  }
  function escAttr(s) { return escHtml(s).replace(/'/g, '&#39;'); }

  // ---------- 截图保存 ----------
  function openShotModal(shot) {
    var m = $('shot-modal');
    if (!m) return;
    var name = $('s-name'), dir = $('s-dir'), meta = $('s-meta');
    if (name) name.value = (shot && shot.name) || defaultName();
    if (dir) dir.value = (shot && shot.dir) || curDir || '';
    if (meta) meta.textContent = shot ? (shot.w + " x " + shot.h + " 像素") : '';
    m.hidden = false;
    setTimeout(function () { try { if (name) { name.focus(); name.select(); } } catch (e) {} }, 30);
  }

  function closeShotModal() {
    var m = $('shot-modal');
    if (m) m.hidden = true;
  }

  var shotBtn = $('shot');
  if (shotBtn) shotBtn.addEventListener('click', function () { post('shot'); });

  var sPick = $('s-pickdir');
  if (sPick) sPick.addEventListener('click', function () { post('pickdir'); });

  var sOk = $('s-ok');
  if (sOk) sOk.addEventListener('click', function () {
    var name = (($('s-name') && $('s-name').value) || '').trim();
    if (!name) { try { $('s-name').focus(); } catch (e) {} return; }
    var dir = (($('s-dir') && $('s-dir').value) || '').trim();
    closeShotModal();
    post('shotsave:' + JSON.stringify({ name: name, dir: dir }));
  });

  var sCancel = $('s-cancel');
  if (sCancel) sCancel.addEventListener('click', function () {
    closeShotModal();
    post('shotcancel');
  });

  // ---------- 保存表单 ----------
  var curDir = '';

  function pad(n) { return String(n).padStart(2, '0'); }
  function defaultName() {
    var d = new Date();
    return '自定义脚本 ' + pad(d.getMonth() + 1) + '-' + pad(d.getDate()) + ' ' + pad(d.getHours()) + ':' + pad(d.getMinutes());
  }

  function openSaveForm() {
    var m = $('name-modal');
    if (!m) return;
    var nm = defaultName();
    var file = $('f-file'), name = $('f-name'), desc = $('f-desc'),
        type = $('f-type'), author = $('f-author'), min = $('f-min'), dir = $('f-dir');
    if (file) file.value = nm.replace(/:/g, '-');
    if (name) name.value = nm;
    if (desc) desc.value = '';
    if (type) type.value = '自定义';
    if (author && !author.value) author.value = '录制';
    if (min) min.value = 5;
    var pd = $('f-postdelay'); if (pd) pd.value = 3;
    if (dir) dir.value = curDir || '';
    m.hidden = false;
    setTimeout(function () { try { if (file) file.focus(); } catch (e) { } }, 30);
  }

  function closeSaveForm() {
    var m = $('name-modal');
    if (m) m.hidden = true;
  }

  var saveBtn = $('save');
  var isRecording = false;
  if (saveBtn) saveBtn.addEventListener('click', function () {
    if (isRecording) { showToast('请先按 F10 停止录制，再保存脚本', 'err'); return; }
    openSaveForm();
  });

  var pick = $('f-pickdir');
  if (pick) pick.addEventListener('click', function () { post('pickdir'); });

  var ok = $('name-ok');
  if (ok) ok.addEventListener('click', function () {
    var fileEl = $('f-file');
    var file = (fileEl && fileEl.value ? fileEl.value : '').trim();
    if (!file) { if (fileEl) fileEl.focus(); return; }
    var parts = {
      file: file,
      name: (($('f-name') && $('f-name').value) || file).trim(),
      type: ($('f-type') && $('f-type').value) || '自定义',
      author: (($('f-author') && $('f-author').value) || '').trim(),
      desc: (($('f-desc') && $('f-desc').value) || '').trim(),
      minutes: ($('f-min') && $('f-min').value) || '5',
      postDelay: ($('f-postdelay') && $('f-postdelay').value) || '3',
      dir: (($('f-dir') && $('f-dir').value) || '').trim()
    };
    closeSaveForm();
    post('save:' + JSON.stringify(parts));
  });

  var cancel = $('name-cancel');
  if (cancel) cancel.addEventListener('click', function () { closeSaveForm(); });

  document.addEventListener('keydown', function (e) {
    var m = $('name-modal');
    if (!m || m.hidden) return;
    if (e.key === 'Escape') { e.preventDefault(); closeSaveForm(); }
    if (e.key === 'Enter' && e.target && e.target.tagName === 'INPUT' && e.target.id !== 'f-dir') {
      e.preventDefault();
      if (ok) ok.click();
    }
  });

  // ---------- 状态渲染 ----------
  function render(st) {
    if (!st || st.t !== 'state') return;

    if (st.catalog) {
      renderCatalog(st.catalog);
      st.catalog = null;
    }

    if (st.shot) {
      openShotModal(st.shot);
      st.shot = null;
    }

    if (typeof st.dir === 'string' && st.dir) {
      curDir = st.dir;
      var dirEl = $('f-dir');
      var modal = $('name-modal');
      if (dirEl && modal && !modal.hidden) dirEl.value = st.dir;
    }

    var status = document.querySelector('.rdr-status');
    if (status) status.classList.toggle('is-recording', !!st.recording);

    var tag = $('state-tag');
    if (tag) {
      tag.textContent = st.recording ? '录制中' : (st.count > 0 ? '已停止' : '待机');
      tag.className = 'tag' + (st.recording ? '' : (st.count > 0 ? ' is-done' : ''));
    }

    var t = $('timer');
    if (t) {
      var secs = Math.floor((st.ms || 0) / 1000);
      t.textContent = pad(Math.floor(secs / 60)) + ':' + pad(secs % 60);
    }

    var c = $('count');
    if (c) c.textContent = (st.count || 0) + ' 个事件' + (st.count > 0 && !st.recording ? '，可保存' : '');

    var h = $('hint');
    if (h) h.textContent = st.hint || '';

    var btn = $('toggle');
    if (btn) {
      btn.textContent = st.recording ? 'F10 停止录制' : 'F9 开始录制';
      btn.classList.toggle('is-recording', !!st.recording);
    }

    isRecording = !!st.recording;
    if (saveBtn) {
      saveBtn.disabled = isRecording;
      saveBtn.setAttribute('aria-disabled', isRecording ? 'true' : 'false');
      saveBtn.title = isRecording ? '录制中不可保存，请先按 F10 停止' : '保存脚本';
    }

    var lc = $('log-count');
    if (lc) lc.textContent = String(st.count || 0);

    if (st.toast) showToast(st.toast, st.toastKind);

    var lines = $('lines');
    if (lines && st.log) lines.textContent = st.log.length ? st.log.join('\n') : '还没有记录';
  }

  if (wv) wv.addEventListener('message', function (ev) { render(ev.data); });
  post('ready');
  setTimeout(function () { post('scan'); }, 600);
})();
