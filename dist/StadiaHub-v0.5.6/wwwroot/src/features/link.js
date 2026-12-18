import { icon } from '../core/icons.js';
import { getState, subscribe, setStatus, toast, pushCommandLog } from '../core/store.js';
import { api } from '../core/api.js';
import { escapeHtml, localTime } from '../core/utils.js';

const NEEDS_PROVISION_KEY = 'stadiahub.link.needsProvision';
const PROVISIONED_KEY = 'stadiahub.link.provisioned';

function readFlag(key) {
  try {
    return sessionStorage.getItem(key) === '1';
  } catch {
    return false;
  }
}

function writeFlag(key, value) {
  try {
    if (value) sessionStorage.setItem(key, '1');
    else sessionStorage.removeItem(key);
  } catch {
    /* storage unavailable: flags stay in-memory only */
  }
}

const TEMPLATE = `
<div class="page page-link lx-page">
  <section class="lx-panel lx-hero">
    <div class="lx-hero-head">
      <div class="lx-hero-copy">
        <div class="lx-eyebrow"><span class="lx-eyebrow-line"></span>连接向导<span class="lx-mode" id="lx-mode">检测中</span></div>
        <h2 id="lx-title">正在读取连接状态…</h2>
        <p id="lx-sub">—</p>
      </div>
      <div class="lx-hero-actions">
        <button class="btn btn-primary lx-btn lx-btn-go" type="button" data-link-action="start-wireless" id="link-start-btn">${icon('play', 16)} <span>启动无线链路</span></button>
        <button class="btn lx-btn lx-btn-quiet" type="button" data-link-action="stop-wireless" id="link-stop-btn">${icon('power', 16)} <span>停止无线链路</span></button>
      </div>
    </div>
    <div class="lx-busy" id="lx-busy" hidden><span class="lx-spinner" aria-hidden="true"></span><span id="lx-busy-text">正在处理…</span></div>

    <div class="lx-steps">
      <article class="lx-step" data-lx-step="guard">
        <div class="lx-step-head"><span class="lx-step-num">1</span><span class="lx-step-tag" data-lx-state="guard">自动</span></div>
        <h3>${icon('shield', 19)} 保护代理</h3>
        <p>启动无线链路时自动暂停 TUN、保留系统代理，无需单独操作。</p>
        <div class="lx-step-detail" data-lx-detail="guard">—</div>
      </article>

      <article class="lx-step" data-lx-step="link">
        <div class="lx-step-head"><span class="lx-step-num">2</span><span class="lx-step-tag" data-lx-state="link">待启动</span></div>
        <h3>${icon('wifi', 19)} 启动无线链路</h3>
        <p>自动启动接收端 → 重置热点 DNS → 开启 5GHz 热点。</p>
        <div class="lx-step-detail" data-lx-detail="link">—</div>
      </article>

      <article class="lx-step" data-lx-step="provision">
        <div class="lx-step-head"><span class="lx-step-num">3</span><span class="lx-step-tag" data-lx-state="provision">按需</span></div>
        <h3>${icon('bluetooth', 19)} BLE 配网 <em>仅首次 / 改密码后</em></h3>
        <p>手柄橙灯模式：同时长按 <kbd>Assistant</kbd> + <kbd>Capture</kbd> 约 6 秒。然后点下面按钮，写入当前 Wi-Fi 密码。</p>
        <div class="lx-step-actions">
          <button class="btn lx-btn lx-btn-soft" type="button" data-link-action="provision-start" id="link-provision-btn">${icon('bluetooth', 16)} <span>BLE 配网</span></button>
        </div>
        <div class="lx-provision-progress" id="link-provision-progress" hidden><span class="lx-spinner" aria-hidden="true"></span><span id="link-provision-status">正在扫描橙灯模式的手柄…</span></div>
        <div class="lx-step-detail" data-lx-detail="provision">—</div>
      </article>

      <article class="lx-step" data-lx-step="connect">
        <div class="lx-step-head"><span class="lx-step-num">4</span><span class="lx-step-tag" data-lx-state="connect">待机</span></div>
        <h3>${icon('gamepad', 19)} 完整重启手柄</h3>
        <p>长按 Stadia 约 <b>4 秒</b>到灯灭 → 等 <b>3–5 秒</b> → 短按 <b>1–2 秒</b>到第一次震动 → 等 <b>20–30 秒</b>。</p>
        <div class="lx-step-detail" data-lx-detail="connect">—</div>
      </article>
    </div>

    <div class="lx-hero-foot">
      <span class="lx-foot-note">${icon('info', 15)} <span>配网成功后必须完整断电重启一次；只短按可能不会进入 Stadia 握手。</span></span>
      <span class="lx-hint" id="lx-hint" hidden></span>
    </div>
  </section>

  <section class="lx-panel lx-usb">
    <div class="lx-usb-left">
      ${icon('usb', 22)}
      <div><strong id="lx-usb-title">USB 有线连接</strong><span id="lx-usb-sub">—</span></div>
    </div>
    <div class="lx-usb-actions">
      <button class="btn lx-btn lx-btn-soft" type="button" data-link-action="wired-start" id="lx-wired-start" hidden>${icon('power', 15)} 启动 USB 桥接</button>
    </div>
  </section>

  <details class="lx-panel lx-advanced" id="lx-advanced">
    <summary>
      <span class="lx-summary-title">${icon('settings', 17)} 热点设置与排障</span>
      <span class="lx-summary-hint">改密码 · 连接诊断 · 操作记录</span>
      <span class="lx-chevron">${icon('chevronDown', 17)}</span>
    </summary>
    <div class="lx-advanced-body">
      <div class="lx-adv-grid">
        <section class="lx-adv-block">
          <h4>热点名称与密码</h4>
          <p class="lx-warn">${icon('alert', 15)} <span>改名称或密码后：<b>保存会自动重置 DNS 并重开热点</b>（UAC 点是）→ <b>重新做第 3 步 BLE 配网</b> → <b>完整重启手柄</b>。不需要再手动点「重置热点服务」。</span></p>
          <form class="lx-form" id="link-hotspot-form" autocomplete="off">
            <label class="lx-field">
              <span>热点名称</span>
              <div class="lx-input">${icon('wifi', 16)}<input name="ssid" id="link-ssid-input" type="text" maxlength="32" placeholder="Stadia Link" spellcheck="false" autocomplete="off" /></div>
            </label>
            <label class="lx-field">
              <span>新密码 <em>留空则不修改</em></span>
              <div class="lx-input">${icon('lock', 16)}<input name="password" id="link-password-input" type="password" minlength="8" maxlength="63" placeholder="WPA2 · 8–63 位" autocomplete="new-password" spellcheck="false" /><button type="button" class="lx-eye" data-link-action="toggle-password" aria-label="显示或隐藏密码">${icon('eye', 16)}</button></div>
            </label>
            <div class="lx-form-row">
              <button class="btn btn-primary lx-btn" type="submit" id="lx-apply-btn">${icon('check', 16)} <span>保存热点设置</span></button>
              <span class="lx-form-note" id="lx-apply-note">—</span>
            </div>
          </form>
          <p class="lx-small">密码只交给 Windows 热点配置与 BLE 配网进程，不写入日志或明文设置文件。</p>
        </section>

        <section class="lx-adv-block">
          <h4>连接诊断</h4>
          <p>状态长时间停在「等待 Stadia 握手」时，先运行握手自检。正常的启动链路和修改热点密码已经自动重置热点 DNS。</p>
          <div class="lx-adv-actions">
            <button class="btn lx-btn lx-btn-soft" type="button" data-link-action="handshake-check" id="link-handshake-check">${icon('activity', 16)} 运行握手自检</button>
            <button class="btn lx-btn lx-btn-soft" type="button" data-link-action="repair-wireless" id="link-hotspot-repair">${icon('refresh', 16)} 重置热点服务（UAC）</button>
          </div>
          <p class="lx-small">「重置热点服务」会重启 Windows 热点服务并重开热点，接收端保持在线。只有排障时才需要点；不要用它代替完整重启手柄。</p>
          <div class="lx-adv-rule"></div>
          <h4>最近操作</h4>
          <div class="lx-log" id="link-command-log"></div>
        </section>
      </div>
    </div>
  </details>
</div>`;

const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

function showHandshakeDiagnosis(ctx, result) {
  const mark = (status) => (status === 'pass' ? '✓' : status === 'warn' ? '!' : status === 'fail' ? '✕' : '·');
  const toneClass = (status) => (status === 'pass' ? 'pass' : status === 'warn' ? 'warn' : status === 'fail' ? 'fail' : 'info');
  const checks = (result?.checks || []).map((check) => `<div class="handshake-check handshake-check-${toneClass(check.status)}">
      <span class="handshake-check-mark">${mark(check.status)}</span>
      <div><strong>${escapeHtml(check.label || check.id || '')}</strong><span>${escapeHtml(check.detail || '')}</span></div>
    </div>`).join('');
  const timeline = `<div class="handshake-meta">
      <span>客户端 <b>${result.clientCount ?? 0}</b></span>
      <span>控制器 <b>${result.controllerCount ?? 0}</b></span>
      <span>游戏手柄 <b>${result.gamepadCount ?? 0}</b></span>
      <span>手柄 DNS 查询 <b>${result.fromControllerQueries ?? 0}</b></span>
    </div>`;
  ctx.openModal({
    eyebrow: 'HANDSHAKE DIAGNOSTICS',
    title: '无线握手自检',
    tone: result?.verdict === 'ok' ? 'default' : 'warn',
    body: `<p class="handshake-summary">${escapeHtml(result?.summary || '诊断完成')}</p>
      ${timeline}
      <div class="handshake-checks">${checks}</div>
      <p class="modal-callout">${escapeHtml(result?.advice || '')}</p>`,
    actions: `<button class="btn btn-primary" data-modal-close>知道了</button>`,
  });
}

function normalizeText(value) {
  return String(value || '').trim();
}

export async function mountLink(root, ctx) {
  root.innerHTML = TEMPLATE;

  let disposed = false;
  let busy = false;
  let busyKind = '';
  let busyLabel = '';
  let needsProvision = readFlag(NEEDS_PROVISION_KEY);
  let provisionedThisSession = readFlag(PROVISIONED_KEY);
  let provisioning = false;
  let provisionStatus = '';
  let provisionError = '';
  const unsubs = [];

  const $ = (id) => document.getElementById(id);
  const setText = (id, text) => {
    const node = $(id);
    if (node) node.textContent = text;
  };
  const isHotspotOn = (status) => String(status?.link?.hotspot?.state || '').toLowerCase() === 'on';
  const isReceiverReady = (status) => Boolean(status?.link?.receiver?.running && status?.link?.receiver?.healthy);

  function persistFlags() {
    writeFlag(NEEDS_PROVISION_KEY, needsProvision);
    writeFlag(PROVISIONED_KEY, provisionedThisSession);
  }

  function setBusy(kind, label) {
    busy = Boolean(kind);
    busyKind = kind || '';
    busyLabel = label || '';
    paint();
  }

  function logAction(text, tone = 'info', detail = '') {
    pushCommandLog({ text, tone, detail });
    renderLog();
  }

  function renderLog() {
    const list = $('link-command-log');
    if (!list) return;
    const log = getState().ui?.commandLog || [];
    if (!log.length) {
      list.innerHTML = '<div class="lx-log-empty">暂无操作记录。</div>';
      return;
    }
    list.innerHTML = log
      .slice(0, 8)
      .map((entry) => `<div class="lx-log-row">
        <span class="lx-log-time">${localTime(entry.at)}</span>
        <span class="lx-log-dot tone-${entry.tone === 'error' ? 'warn' : entry.tone === 'success' ? 'good' : 'idle'}"></span>
        <span class="lx-log-text">${escapeHtml(entry.text)}</span>
        <span class="lx-log-detail">${escapeHtml(entry.detail || '')}</span>
      </div>`)
      .join('');
  }

  function setStep(name, state, tag, detail) {
    const el = root.querySelector(`[data-lx-step="${name}"]`);
    if (!el) return;
    el.classList.remove('is-done', 'is-active', 'is-warn');
    if (state === 'done') el.classList.add('is-done');
    else if (state === 'active') el.classList.add('is-active');
    else if (state === 'warn') el.classList.add('is-warn');
    const tagEl = el.querySelector(`[data-lx-state="${name}"]`);
    if (tagEl) tagEl.textContent = tag;
    const detailEl = el.querySelector(`[data-lx-detail="${name}"]`);
    if (detailEl) detailEl.textContent = detail;
  }

  function paint() {
    if (disposed) return;
    const state = getState();
    const status = state.status || {};
    const proxy = status.proxy || {};
    const guard = proxy.guard || {};
    const hotspot = status.link?.hotspot || {};
    const receiver = status.link?.receiver || {};
    const wired = status.link?.wiredBridge || {};
    const hotspotOn = isHotspotOn(status);
    const receiverReady = isReceiverReady(status);
    const chainReady = hotspotOn && receiverReady;
    const clients = Number(hotspot.clientCount || 0);
    const controllers = Number(receiver.controllerCount || 0);
    const mode = status.link?.mode || 'offline';
    const wireless = mode === 'wireless' && Boolean(status.controller?.connected);
    const wiredOn = mode === 'wired' && Boolean(status.controller?.connected);
    const demo = Boolean(status.demo);
    const battery = status.controller?.batteryPercent;
    const guardActive = Boolean(guard.active);

    // --- hero state -------------------------------------------------------
    let title;
    let sub;
    let modeLabel = '未连接';
    if (demo) {
      title = '演示信号';
      sub = '当前是演示数据，不是真实手柄。关闭演示模式后再连接真实手柄。';
      modeLabel = '演示信号';
    } else if (wireless) {
      title = '已连接 · 无线在线';
      sub = `电量 ${battery ?? '—'}% · 手柄输入正在实时送到主控台与 3D 展示。`;
      modeLabel = '无线已连接';
    } else if (wiredOn) {
      title = '已连接 · USB 有线';
      sub = `电量 ${battery ?? '—'}% · 正在使用 USB，无需配置无线。若要改用无线：长按 Stadia 4 秒关机、拔掉 USB，再启动无线链路。`;
      modeLabel = 'USB 已连接';
    } else if (!chainReady) {
      const partial = receiver.running || hotspotOn;
      title = partial ? '无线链路未就绪' : '先启动无线链路';
      sub = partial
        ? '接收端或热点缺少其一。点「启动无线链路」自动重建，然后按第 4 步完整重启手柄。'
        : '点「启动无线链路」会自动暂停 TUN、启动接收端、重置热点 DNS 并开启 5GHz 热点。';
      modeLabel = partial ? '需重建' : '未连接';
    } else if (needsProvision) {
      title = '下一步：BLE 配网';
      sub = '热点密码或名称已修改。让手柄进入橙灯模式，点第 3 步「BLE 配网」，然后按第 4 步完整断电重启。';
      modeLabel = '需要配网';
    } else if (controllers > 0) {
      title = '正在完成握手…';
      sub = '接收端已发现控制器，正在等待输入通道就绪。';
      modeLabel = '握手中';
    } else if (clients > 0) {
      title = 'Wi-Fi 已连上，等待 Stadia 握手';
      sub = '现在做第 4 步 · 完整断电重启手柄：长按 Stadia 约 4 秒到灯灭 → 等 3–5 秒 → 短按 1–2 秒到第一次震动 → 等 20–30 秒。只短按可能不会连接。';
      modeLabel = '等待握手';
    } else {
      title = '等待手柄开机';
      sub = '按 Stadia 键约 1–2 秒开机。首次使用或改过热点密码，请先完成第 3 步 BLE 配网。';
      modeLabel = '链路就绪';
    }
    setText('lx-title', title);
    setText('lx-sub', sub);
    setText('lx-mode', modeLabel);

    // --- hero actions -----------------------------------------------------
    const startBtn = $('link-start-btn');
    const stopBtn = $('link-stop-btn');
    const canStart = !wireless && !wiredOn && !demo && !chainReady;
    const canStop = Boolean(receiver.running || hotspotOn || guardActive);
    if (startBtn) {
      startBtn.hidden = !canStart;
      startBtn.disabled = busy;
    }
    if (stopBtn) {
      stopBtn.hidden = !canStop;
      stopBtn.disabled = busy;
    }
    const busyBar = $('lx-busy');
    if (busyBar) busyBar.hidden = !busy;
    setText('lx-busy-text', busyLabel || '正在处理…');

    // --- steps ------------------------------------------------------------
    // 1. proxy guard
    if (guardActive) {
      setStep('guard', 'done', '已保护', guard.pausedTun ? 'TUN 已暂停 · 系统代理保持在线' : '代理共存保护中 · 系统代理保持在线');
    } else if (!proxy.detected) {
      setStep('guard', 'done', '无需处理', '未检测到本地代理；无线链路仍可使用');
    } else if (proxy.tunEnabled) {
      setStep('guard', 'active', '自动处理', `启动时自动暂停 TUN，保留系统代理 :${proxy.mixedPort || 7897}`);
    } else {
      setStep('guard', 'pending', '就绪', `系统代理 :${proxy.mixedPort || 7897} 可用；启动时自动接管`);
    }

    // 2. wireless chain
    if (chainReady) {
      const net = `${hotspot.ssid || '热点'} 已开启`;
      setStep('link', 'done', '已就绪', `接收端在线 · ${net}${clients > 0 ? ` · ${clients} 台设备已连 Wi-Fi` : ''}`);
    } else if (busy && busyKind === 'wireless') {
      setStep('link', 'active', '进行中', busyLabel || '正在启动接收端与热点…');
    } else if (receiver.running || hotspotOn) {
      setStep('link', 'warn', '需重建', `接收端${receiver.running ? '已启动' : '未启动'} · 热点${hotspotOn ? '已开' : '已关'} → 点「启动无线链路」重建`);
    } else {
      setStep('link', 'pending', '待启动', '点上方「启动无线链路」一次完成');
    }

    // 3. BLE provisioning
    const provisioned = provisionedThisSession || wireless || (chainReady && (clients > 0 || controllers > 0));
    if (provisioning) {
      setStep('provision', 'active', '配网中', '让手柄保持橙灯模式并靠近电脑…');
    } else if (needsProvision) {
      setStep('provision', 'warn', '需要重新配网', '密码或名称已改：先 BLE 配网，再按第 4 步完整重启手柄');
    } else if (provisioned) {
      const detail = wireless
        ? '已写入并已连接'
        : provisionedThisSession
          ? '凭据已写入当前热点 → 现在完整断电重启手柄'
          : '已写入当前热点；下一步完整重启手柄';
      setStep('provision', 'done', '已配网', detail);
    } else {
      setStep('provision', 'pending', '按需', chainReady ? '仅首次使用或更换热点后需要；配网成功后必须完整重启手柄' : '先启动无线链路，再进行 BLE 配网');
    }
    const provBtn = $('link-provision-btn');
    if (provBtn) {
      // Once Wi-Fi is already associated (or we're connected), re-provisioning is
      // not the next step — the remaining step is a full controller restart.
      provBtn.hidden = Boolean((clients > 0 || wireless || wiredOn) && !needsProvision);
      provBtn.disabled = busy || !chainReady;
      provBtn.title = chainReady ? '扫描橙灯模式的手柄并写入当前热点密码' : '请先启动无线链路';
    }
    const provProgress = $('link-provision-progress');
    if (provProgress) {
      provProgress.hidden = !(provisioning || provisionError);
      if (provisioning || provisionError) setText('link-provision-status', provisionStatus || provisionError || '正在扫描橙灯模式的手柄…');
    }

    // 4. controller boot / connect
    if (wireless) {
      setStep('connect', 'done', '已连接', `无线在线 · 电量 ${battery ?? '—'}% · 输入已送达`);
    } else if (wiredOn) {
      setStep('connect', 'done', '已连接', `USB 有线 · 电量 ${battery ?? '—'}%`);
    } else if (controllers > 0) {
      setStep('connect', 'active', '握手中', '已发现控制器，等待输入通道就绪');
    } else if (needsProvision) {
      setStep('connect', 'pending', '配网后', '先完成第 3 步 BLE 配网');
    } else if (chainReady && clients > 0) {
      setStep('connect', 'active', '完整重启', `Wi-Fi 已连（${clients} 台设备），但尚未握手 → 完整断电重启手柄`);
    } else if (chainReady) {
      setStep('connect', 'active', '等待开机', '按 Stadia 键 1–2 秒开机；首次或改过密码先做第 3 步');
    } else {
      setStep('connect', 'pending', '待机', '完成第 2 步后再操作手柄');
    }

    // --- contextual hint --------------------------------------------------
    const hint = $('lx-hint');
    let hintText = '';
    let hintTone = '';
    if (!wireless && !wiredOn && !demo) {
      if (needsProvision) {
        hintText = '密码或热点名称已修改：请按第 3 步重新配网，再按第 4 步完整重启。';
        hintTone = 'warn';
      } else if (provisionedThisSession && controllers === 0) {
        hintText = '配网凭据已写入：现在做第 4 步，完整断电重启手柄。';
        hintTone = 'good';
      } else if (provisionedThisSession && controllers > 0) {
        hintText = '配网已完成，等待握手建立…';
        hintTone = 'good';
      } else if (chainReady && clients > 0 && controllers === 0) {
        hintText = 'Wi-Fi 已关联；只短按通常不会连接，必须完整断电重启。';
        hintTone = 'warn';
      }
    } else if (wireless) {
      hintText = '已连接：无线模式下不要热插 USB，也不要改热点设置。';
      hintTone = 'good';
    }
    if (hint) {
      hint.hidden = !hintText;
      hint.textContent = hintText;
      hint.className = `lx-hint${hintTone ? ` is-${hintTone}` : ''}`;
    }

    // --- USB row ----------------------------------------------------------
    let usbTitle;
    let usbSub;
    if (wiredOn) {
      usbTitle = `USB 有线已连接${battery != null ? ` · 电量 ${battery}%` : ''}`;
      usbSub = '正在使用 USB。若要切回无线：先长按 Stadia 4 秒关机并拔掉 USB，再启动无线链路。';
    } else if (wired.running) {
      usbTitle = 'USB 有线桥接就绪';
      usbSub = '要改用 USB：先长按 Stadia 4 秒关机，再插线。无线在线时不要热插。';
    } else {
      usbTitle = 'USB 有线桥接未启动';
      usbSub = '启动桥接后，先长按 Stadia 4 秒关机，再插 USB 线即可使用。';
    }
    setText('lx-usb-title', usbTitle);
    setText('lx-usb-sub', usbSub);
    const wiredBtn = $('lx-wired-start');
    if (wiredBtn) {
      wiredBtn.hidden = Boolean(wired.running);
      wiredBtn.disabled = busy;
    }

    // --- advanced form ----------------------------------------------------
    const ssidInput = $('link-ssid-input');
    if (ssidInput && !ssidInput.dataset.dirty && document.activeElement !== ssidInput) {
      ssidInput.value = hotspot.ssid || '';
    }
    const applyBtnLabel = document.querySelector('#lx-apply-btn span');
    if (applyBtnLabel) applyBtnLabel.textContent = hotspotOn ? '保存并重置热点' : '保存热点设置';
    const applyNote = $('lx-apply-note');
    if (applyNote) {
      applyNote.textContent = hotspotOn
        ? '热点开启中：保存会自动重置 DNS（UAC 点是）并重开热点。'
        : '热点未开启：下次启动无线链路时会自动重置 DNS。';
    }
    const applyBtn = $('lx-apply-btn');
    if (applyBtn) applyBtn.disabled = busy;
    const checkBtn = $('link-handshake-check');
    if (checkBtn) checkBtn.disabled = busy;
    const repairBtn = $('link-hotspot-repair');
    if (repairBtn) repairBtn.disabled = busy;

    renderLog();
  }

  unsubs.push(subscribe(() => paint()));

  // Windows keeps the old client-DNS binding after the tethering service has
  // been cycled. Resetting icssvc (once per chain start / password change,
  // with a UAC prompt) is the empirically proven repair. See VERIFICATION §1.24.
  async function resetIcsWithUac(label = '重置热点服务（icssvc）+ 恢复热点适配器 DNS') {
    logAction(label + '（UAC 授权）');
    toast('需要管理员授权（UAC）', {
      tone: 'info',
      detail: '请在弹出的 Windows 窗口点「是」。接收端保持在线，热点会短暂关闭后重新开启。',
    });
    try {
      const result = await api.hotspotResetIcs();
      logAction('Windows 热点服务已重置', 'success', result?.message || '');
      return true;
    } catch (error) {
      logAction('热点服务重置未完成', 'error', error?.message || '');
      toast('未能重置 Windows 热点服务', {
        tone: 'warn',
        detail: `${error?.message || ''} 若一直停在等待握手：在「热点设置与排障」里点「重置热点服务（UAC）」，并允许 UAC。`,
      });
      return false;
    }
  }

  async function refresh() {
    try {
      const status = await api.status();
      setStatus(status);
      return status;
    } catch (error) {
      toast('无法刷新状态', { tone: 'error', detail: error?.message });
      return null;
    }
  }

  async function startWireless() {
    const status = getState().status || {};
    const receiver = status.link?.receiver || {};
    const hotspot = status.link?.hotspot || {};
    const hotspotOn = isHotspotOn(status);
    setBusy('wireless', '步骤 1/3 · 启用代理共存保护…');
    try {
      if (!status.proxy?.guard?.active) {
        logAction('启用代理共存保护');
        await api.proxyGuardEnable();
        logAction('共存保护已启用，系统代理保持在线', 'success');
      } else {
        logAction('共存保护已启用');
      }

      setBusy('wireless', '步骤 2/3 · 启动接收端并绑定 DNS…');
      const receiverReadyBefore = Boolean(receiver.running && receiver.healthy);
      let icsResetOk = false;
      let icsAttempted = false;
      if (hotspotOn && receiverReadyBefore) {
        setBusy('wireless', '步骤 2/3 · 重置热点 DNS（UAC 点是）…');
        logAction('接收端与热点均已运行：重置热点服务以刷新客户端 DNS 路径');
        icsAttempted = true;
        icsResetOk = await resetIcsWithUac();
      }
      if (hotspotOn && !receiverReadyBefore) {
        logAction('热点已开而接收端未就绪：先关闭热点以重建 DNS 绑定顺序');
        await api.hotspotStop();
      }
      if (!receiverReadyBefore) {
        logAction('启动 Stadiacast 接收端（绑定 53/443/8008）');
        await api.receiverStart();
        logAction('接收端已启动，等待 2.6 秒让 DNS sink 绑定', 'success');
        setBusy('wireless', '步骤 2/3 · 等待接收端绑定 DNS…');
        await sleep(2600);
      }
      if (!icsAttempted) {
        setBusy('wireless', '步骤 2/3 · 重置热点 DNS（UAC 点是）…');
        icsResetOk = await resetIcsWithUac();
      }

      setBusy('wireless', '步骤 3/3 · 开启 5GHz 热点…');
      logAction('开启 5GHz Windows 热点');
      const fresh = await refresh();
      if (!isHotspotOn(fresh || {})) {
        await api.hotspotStart();
        logAction('5GHz 热点已开启', 'success');
      }
      await refresh();
      if (icsResetOk) {
        toast('无线链路已就绪 · 热点 DNS 已自动重置', {
          tone: 'success',
          detail: '现在按第 4 步：完整断电重启手柄（长按 4 秒到灯灭 → 等 3–5 秒 → 短按 1–2 秒到第一次震动 → 等 20–30 秒）。',
        });
        logAction('等待手柄连接', 'info', '热点 DNS 已自动重置；请完整断电重启手柄');
      } else {
        toast('热点已开启，但 DNS 重置未完成', {
          tone: 'warn',
          detail: '若一直 controllers=0：在「热点设置与排障」点「重置热点服务（UAC）」，然后完整断电重启手柄。',
        });
        logAction('等待手柄连接', 'warn', 'DNS 重置未完成；若一直等待握手，请到排障里重置热点服务');
      }
    } catch (error) {
      const detail = String(error?.detail || '').trim();
      const brief = detail.replace(/\s+/g, ' ').slice(0, 600);
      logAction('启动无线链路失败', 'error', (error?.message || '') + (detail ? ' · ' + brief : ''));
      toast('启动无线链路失败', {
        tone: 'error',
        detail: detail ? `${error?.message || '启动失败'} · ${brief}` : (error?.message || '请查看「热点设置与排障」里的最近操作。'),
      });
      await refresh();
    } finally {
      setBusy('', '');
    }
  }

  async function stopWireless() {
    setBusy('stop', '正在停止无线链路…');
    try {
      logAction('停止无线链路');
      const status = getState().status || {};
      if (status.link?.receiver?.running) {
        await api.receiverStop();
        logAction('接收端已停止', 'success');
      }
      const fresh = await refresh();
      if (isHotspotOn(fresh || {})) {
        await api.hotspotStop();
        logAction('热点已关闭', 'success');
      }
      if (fresh?.proxy?.guard?.active) {
        await api.proxyGuardDisable();
        logAction('原代理模式已恢复', 'success');
      }
      await refresh();
      toast('无线链路已停止', { tone: 'success', detail: '接收端、热点与代理保护均已收束。' });
    } catch (error) {
      logAction('停止无线链路失败', 'error', error?.message || '');
      toast('停止无线链路失败', { tone: 'error', detail: error?.message });
      await refresh();
    } finally {
      setBusy('', '');
    }
  }

  async function provision() {
    if (busy) return;
    const status = getState().status || {};
    if (!isHotspotOn(status) || !isReceiverReady(status)) {
      toast('先启动无线链路', { tone: 'warn', detail: '热点和接收端就绪后，再让手柄进入橙灯模式并做 BLE 配网。' });
      return;
    }
    busy = true;
    provisioning = true;
    provisionError = '';
    provisionStatus = '正在扫描橙灯模式的手柄（约 8 秒）…';
    paint();
    setBusy('provision', '正在 BLE 配网：扫描橙灯模式的手柄…');
    const btn = $('link-provision-btn');
    if (btn) btn.disabled = true;
    logAction('开始 BLE Wi-Fi 配网', 'info', status.link?.hotspot?.ssid || '');
    try {
      const result = await api.provision({ ssid: status.link?.hotspot?.ssid || '', password: '' });
      provisionStatus = '配网完成';
      provisionedThisSession = true;
      needsProvision = false;
      persistFlags();
      logAction('BLE 配网完成', 'success', result?.message || '');
      toast('BLE 配网完成 · 现在完整断电重启手柄', {
        tone: 'success',
        detail: '长按 Stadia 约 4 秒到灯灭 → 等 3–5 秒 → 短按 1–2 秒到第一次震动 → 等 20–30 秒。只短按可能不会连接。',
      });
      await refresh();
    } catch (error) {
      provisionError = error?.message || '配网失败';
      provisionStatus = provisionError;
      logAction('BLE 配网失败', 'error', provisionError);
      toast('BLE 配网失败', { tone: 'error', detail: provisionError });
    } finally {
      provisioning = false;
      setBusy('', '');
      const progress = $('link-provision-progress');
      if (progress && !provisionError) progress.hidden = true;
    }
  }

  async function repairWireless() {
    if (busy) return;
    const status = getState().status || {};
    if (!isReceiverReady(status)) {
      toast('接收端未就绪', { tone: 'warn', detail: '先点「启动无线链路」；若链路已在运行，请稍等接收端上线。' });
      return;
    }
    setBusy('repair', '正在重置热点服务并重开热点…');
    try {
      const resetOk = await resetIcsWithUac('排障：重置热点服务（icssvc）');
      if (!resetOk) return;
      const after = await refresh();
      if (!isHotspotOn(after || {})) {
        logAction('重新开启 5GHz 热点');
        await api.hotspotStart();
      }
      await refresh();
      toast('热点 DNS 已重置 · 请完整断电重启手柄', {
        tone: 'success',
        detail: '现在做第 4 步：长按约 4 秒关机 → 等 3–5 秒 → 短按 1–2 秒到第一次震动 → 等 20–30 秒。',
      });
    } catch (error) {
      logAction('重置热点服务失败', 'error', error?.message || '');
      toast('重置热点服务失败', { tone: 'error', detail: error?.message });
      await refresh();
    } finally {
      setBusy('', '');
    }
  }

  async function runAction(action, trigger) {
    if (busy && action !== 'toggle-password') return;
    const status = getState().status || {};
    if (action === 'toggle-password') {
      const input = $('link-password-input');
      if (input) {
        input.type = input.type === 'password' ? 'text' : 'password';
        if (trigger) trigger.innerHTML = icon(input.type === 'password' ? 'eye' : 'eyeOff', 16);
      }
      return;
    }
    if (action === 'start-wireless') {
      await startWireless();
      return;
    }
    if (action === 'stop-wireless') {
      await stopWireless();
      return;
    }
    if (action === 'provision-start') {
      await provision();
      return;
    }
    if (action === 'handshake-check') {
      setBusy('check', '正在运行握手自检…');
      try {
        logAction('运行无线握手自检（只读）');
        const result = await api.handshakeDiagnose();
        logAction('握手自检完成', result?.verdict === 'ok' ? 'success' : 'info', result?.summary || '');
        showHandshakeDiagnosis(ctx, result);
      } catch (error) {
        logAction('握手自检失败', 'error', error?.message || '');
        toast('握手自检失败', { tone: 'error', detail: error?.message });
      } finally {
        setBusy('', '');
      }
      return;
    }
    if (action === 'repair-wireless') {
      await repairWireless();
      return;
    }
    if (action === 'wired-start') {
      const wired = status.link?.wiredBridge || {};
      if (wired.running) return;
      setBusy('wired', '正在启动 USB 有线桥接…');
      try {
        logAction('启动 USB 有线桥接');
        await api.wiredStart();
        logAction('USB 有线桥接已启动', 'success');
        toast('USB 有线桥接已启动', { tone: 'success', detail: '先长按 Stadia 约 4 秒关机，再插 USB 线即可使用。' });
        await refresh();
      } catch (error) {
        logAction('启动 USB 桥接失败', 'error', error?.message || '');
        toast('启动 USB 桥接失败', { tone: 'error', detail: error?.message });
      } finally {
        setBusy('', '');
      }
    }
  }

  async function onSubmit(event) {
    if (event.target.id !== 'link-hotspot-form') return;
    event.preventDefault();
    if (busy) return;
    const ssid = normalizeText($('link-ssid-input')?.value);
    const password = $('link-password-input')?.value || '';
    if (ssid.length < 1 || ssid.length > 32) {
      toast('热点名称需要 1–32 个字符', { tone: 'warn' });
      return;
    }
    if (password && password.length < 8) {
      toast('WPA2 密码至少需要 8 位', { tone: 'warn' });
      return;
    }
    const before = getState().status || {};
    const oldSsid = before.link?.hotspot?.ssid || '';
    const wasOn = isHotspotOn(before);
    const credentialChanged = Boolean(password) || ssid !== oldSsid;
    busy = true;
    busyKind = 'configure';
    busyLabel = wasOn ? '正在保存配置：随后会弹出 UAC 重置热点 DNS…' : '正在保存热点设置…';
    paint();
    try {
      logAction('应用热点配置', 'info', ssid);
      const result = await api.hotspotConfigure(password ? { ssid, password } : { ssid });
      logAction('热点配置已应用', 'success', result?.message || '');
      const passInput = $('link-password-input');
      if (passInput) passInput.value = '';
      const ssidInput = $('link-ssid-input');
      if (ssidInput) delete ssidInput.dataset.dirty;

      let icsOk = true;
      if (wasOn) {
        busyLabel = '正在自动重置热点 DNS（UAC 弹窗请点「是」）…';
        paint();
        icsOk = await resetIcsWithUac('保存热点设置后重置热点服务');
        const afterReset = await refresh();
        if (!isHotspotOn(afterReset || {})) {
          logAction('重新开启 5GHz 热点');
          await api.hotspotStart();
        }
        await refresh();
      } else {
        await refresh();
      }

      if (credentialChanged) {
        needsProvision = true;
        provisionedThisSession = false;
        persistFlags();
      }
      paint();

      if (credentialChanged) {
        const detail = wasOn
          ? `${icsOk ? '已自动重置 DNS 并重开热点' : '热点已重开，但 DNS 重置未完成'}。下一步：让手柄进入橙灯模式 → 点第 3 步「BLE 配网」→ 完整断电重启手柄。`
          : '启动无线链路时会自动重置 DNS 并开启热点。随后：点第 3 步「BLE 配网」→ 完整断电重启手柄。';
        toast('热点已更新 · 还需要 BLE 配网', { tone: 'success', detail });
        logAction('热点凭据已修改：需要重新 BLE 配网并完整重启手柄', 'info');
      } else {
        toast('热点设置已保存', {
          tone: 'success',
          detail: wasOn ? '热点保持开启。' : '启动无线链路时会自动重置 DNS。',
        });
      }
    } catch (error) {
      logAction('保存热点设置失败', 'error', error?.message || '');
      toast('保存热点设置失败', { tone: 'error', detail: error?.message });
      await refresh();
    } finally {
      busy = false;
      busyKind = '';
      busyLabel = '';
      paint();
    }
  }

  const onInput = (event) => {
    if (event.target.id === 'link-ssid-input') event.target.dataset.dirty = '1';
  };
  const onClick = (event) => {
    const el = event.target.closest('[data-link-action]');
    if (!el) return;
    runAction(el.dataset.linkAction, el);
  };
  root.addEventListener('input', onInput);
  root.addEventListener('click', onClick);
  root.addEventListener('submit', onSubmit);
  unsubs.push(() => root.removeEventListener('input', onInput));
  unsubs.push(() => root.removeEventListener('click', onClick));
  unsubs.push(() => root.removeEventListener('submit', onSubmit));

  paint();
  await refresh();

  return {
    cleanup() {
      disposed = true;
      for (const unsub of unsubs) {
        try {
          unsub();
        } catch {
          /* noop */
        }
      }
    },
  };
}
