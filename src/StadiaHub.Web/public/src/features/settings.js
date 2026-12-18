import { icon, brandMark } from '../core/icons.js';
import { getState, subscribe, setSettings, toast, pushCommandLog } from '../core/store.js';
import { api } from '../core/api.js';
import { escapeHtml } from '../core/utils.js';

const TEMPLATE = `
<div class="page page-settings">
  <div class="settings-grid">
    <div class="settings-main">
      <section class="panel settings-section">
        <div class="section-head">
          <div><div class="panel-kicker"><span>APPEARANCE & MOTION</span></div><h3>外观与动效</h3></div>
          <span class="section-icon">${icon('spark', 18, 1.5)}</span>
        </div>
        <div class="settings-rows">
          <div class="setting-row">
            <div class="setting-copy"><strong>界面动效</strong><span>允许柔和的页面过渡、载入动画与背景呼吸。</span></div>
            <label class="switch"><input type="checkbox" data-setting-toggle="animations" /><span class="switch-track"><i></i></span></label>
          </div>
          <div class="setting-row">
            <div class="setting-copy"><strong>降低动态效果</strong><span>减少旋转与过渡，适合对动态敏感的使用场景；系统“减少动态效果”设置也会被尊重。</span></div>
            <label class="switch"><input type="checkbox" data-setting-toggle="reduceMotion" /><span class="switch-track"><i></i></span></label>
          </div>
          <div class="setting-row setting-row-static">
            <div class="setting-copy"><strong>视觉主题</strong><span>深空任务控制 — 以真实遥测为主的冷色仪表盘。</span></div>
            <div class="theme-swatch"><span></span><span></span><span></span><b>OBSIDIAN / CYAN</b></div>
          </div>
        </div>
      </section>

      <section class="panel settings-section">
        <div class="section-head">
          <div><div class="panel-kicker"><span>DRIVER STACK</span></div><h3>驱动环境</h3></div>
          <button class="btn btn-ghost btn-sm" data-settings-action="install-drivers" id="settings-driver-action">${icon('download', 14)} 检查并补齐驱动</button>
        </div>
        <div class="driver-readiness" id="settings-drivers"></div>
        <p class="settings-footnote">${icon('info', 13)} 已就绪时不会改动系统；缺失时才会请求 UAC 运行 Hub 管理的官方安装器，并配置 HidHide 白名单。不会添加自启动或桌面快捷方式。</p>
      </section>

      <section class="panel settings-section">
        <div class="section-head">
          <div><div class="panel-kicker"><span>SIGNAL & CONNECTION</span></div><h3>信号与连接</h3></div>
          <span class="section-icon">${icon('gamepad', 18, 1.5)}</span>
        </div>
        <div class="settings-rows">
          <div class="setting-row">
            <div class="setting-copy"><strong>信号源</strong><span>正常使用请选择“实体手柄”。演示模式由本地引擎生成 250Hz 信号，用于预览界面和测试布局，不代表真实设备。</span></div>
            <button class="segmented" data-demo-toggle role="switch" aria-checked="false">
              <span data-demo-choice="off">实体手柄</span><span data-demo-choice="on">演示信号</span>
            </button>
          </div>
          <div class="setting-row">
<div class="setting-copy"><strong>虚拟手柄模式</strong><span>偏好会在下一次启动有线桥接或接收端时写入并应用；Xbox 模式已在本机充分验证，PS4 仍属实验路径。</span></div>
            <div class="segmented segmented-static" data-setting-choice="preferredGamepadMode">
              <button data-choice="xbox">Xbox 360</button><button data-choice="ps4">DualShock 4</button>
            </div>
          </div>
          <div class="setting-row">
            <div class="setting-copy"><strong>遥测采样率</strong><span>Hub 内部遥测循环的目标频率；默认 250Hz，与手柄无线目标一致。</span></div>
            <select class="select" data-setting-select="telemetryRateHz">
              <option value="250">250 Hz · 高精度</option>
              <option value="125">125 Hz · 平衡</option>
              <option value="60">60 Hz · 省电</option>
            </select>
          </div>
        </div>
      </section>

      <section class="panel settings-section">
        <div class="section-head">
          <div><div class="panel-kicker"><span>STARTUP & LIFECYCLE</span></div><h3>启动与生命周期</h3></div>
          <span class="section-icon">${icon('power', 18, 1.5)}</span>
        </div>
        <div class="settings-rows">
          <div class="setting-row">
            <div class="setting-copy"><strong>随 Windows 登录启动 Stadia Hub</strong><span>只注册 Stadia Hub 这一个应用入口，不创建任何 VBS/PS1 启动脚本；默认关闭，由你显式开启。</span></div>
            <label class="switch"><input type="checkbox" data-setting-toggle="launchAtLogin" /><span class="switch-track"><i></i></span></label>
          </div>
          <div class="setting-row setting-row-static">
            <div class="setting-copy"><strong>单实例与退出收束</strong><span>Stadia Hub 始终只有一份；退出时自动停止由它启动的接收端，并恢复被共存保护暂时隔离的代理状态。</span></div>
            <span class="badge badge-good">${icon('check', 12)} 设计约束</span>
          </div>
          <div class="setting-row setting-row-static">
            <div class="setting-copy"><strong>旧版启动脚本</strong><span>归档中的 VBS/PS1 仅作为审计备份，不再由系统启动。Hub 不依赖、也不会恢复它们的自启动。</span></div>
            <span class="badge">不启用</span>
          </div>
        </div>
      </section>

      <section class="panel settings-section">
        <div class="section-head">
          <div><div class="panel-kicker"><span>PRIVACY & SAFETY</span></div><h3>安全与隐私</h3></div>
          <span class="section-icon">${icon('shield', 18, 1.5)}</span>
        </div>
        <div class="privacy-notes">
          <div>${icon('lock', 17)}<div><strong>Wi-Fi 密码永不进日志</strong><span>只交给 Windows 热点配置与本地 BLE 配网进程；本页不会显示或回填已保存的密码。</span></div></div>
          <div>${icon('shield', 17)}<div><strong>TUN 隔离前先留退路</strong><span>共存保护先记录原代理模式；关闭无线链路时恢复。若异常中断，下一次启动 Hub 会检查并提示恢复。</span></div></div>
          <div>${icon('info', 17)}<div><strong>本地闭环</strong><span>所有控制面与遥测都在环回地址；没有云端账号、没有上传。</span></div></div>
        </div>
      </section>
    </div>

    <aside class="settings-side">
      <section class="panel about-panel">
        <div class="about-brand">${brandMark(52)}<div><span class="eyebrow">STADIA HUB</span><strong>控制器指挥舱</strong></div></div>
        <p>把一对多、彼此冲突的脚本与驱动，收束成一个可观察、可恢复、由你掌控的本地控制面。</p>
        <div class="about-meta">
          <div><span>VERSION</span><b class="mono" id="about-version">0.5.5</b></div>
          <div><span>RUNTIME</span><b class="mono">.NET 7 · WinRT · WebView2</b></div>
          <div><span>GEOMETRY</span><b class="mono">SCULTA 0.4.7</b></div>
          <div><span>UI</span><b class="mono">VANILLA ES MODULES</b></div>
        </div>
        <div class="about-foot">${icon('spark', 14)} Crafted for the controller that deserved a longer life.</div>
      </section>

      <section class="panel diagnostics-panel">
        <div class="section-head">
          <div><div class="panel-kicker"><span>DIAGNOSTICS</span></div><h3>诊断快照</h3></div>
          <button class="icon-btn" data-settings-action="refresh-diagnostics" aria-label="刷新诊断">${icon('refresh', 15)}</button>
        </div>
        <div class="diag-list" id="settings-diagnostics"><div class="event-empty"><span class="event-empty-orb"></span><span>正在读取本地诊断…</span></div></div>
        <div class="diag-actions">
          <button class="btn btn-ghost btn-sm" data-settings-action="copy-diagnostics">${icon('copy', 14)} 复制诊断</button>
          <button class="btn btn-ghost btn-sm" data-settings-action="goto-link">${icon('link', 14)} 连接中心</button>
        </div>
      </section>

      <section class="panel shortcuts-panel">
        <div class="section-head"><div><div class="panel-kicker"><span>KEYBOARD</span></div><h3>快捷导航</h3></div><span class="section-icon">${icon('terminal', 17, 1.5)}</span></div>
        <div class="shortcut-row"><span>切换主控台 → 设置</span><div><kbd>1</kbd><kbd>2</kbd><kbd>3</kbd><kbd>4</kbd><kbd>5</kbd></div></div>
        <div class="shortcut-row"><span>3D 手柄</span><div><kbd>拖动</kbd><kbd>滚轮</kbd></div></div>
        <div class="shortcut-row"><span>重置本轮测试</span><div><kbd>实验室 → 重置本轮</kbd></div></div>
      </section>
    </aside>
  </div>
</div>`;

let diagnosticsCache = null;

function setControlsFromSettings() {
  const settings = getState().settings;
  for (const input of document.querySelectorAll('[data-setting-toggle]')) {
    input.checked = Boolean(settings[input.dataset.settingToggle]);
  }
  for (const select of document.querySelectorAll('[data-setting-select]')) {
    select.value = String(settings[select.dataset.settingSelect]);
  }
  for (const group of document.querySelectorAll('[data-setting-choice]')) {
    const key = group.dataset.settingChoice;
    for (const btn of group.querySelectorAll('[data-choice]')) {
      btn.classList.toggle('is-active', settings[key] === btn.dataset.choice);
    }
  }
  for (const btn of document.querySelectorAll('[data-demo-toggle]')) {
    const demoOn = Boolean(settings.demoMode);
    btn.setAttribute('aria-checked', String(demoOn));
    for (const choice of btn.querySelectorAll('[data-demo-choice]')) {
      choice.classList.toggle('is-active', choice.dataset.demoChoice === (demoOn ? 'on' : 'off'));
    }
  }
}

let driverSetup = null;

function renderDrivers() {
  const host = document.getElementById('settings-drivers');
  if (!host) return;
  // Prefer the freshly-probed /api/drivers/status snapshot: after an elevated
  // install the global /api/status cache can still hold the pre-install
  // MISSING values, which kept the cards yellow until the app was restarted.
  const globalDrivers = getState().status?.drivers || {};
  const d = driverSetup
    ? { vigem: driverSetup.vigem, hidhide: driverSetup.hidhide, vbcable: driverSetup.vbcable }
    : globalDrivers;
  const rows = [
    ['ViGEmBus', '虚拟 Xbox / PS4 手柄总线', d.vigem],
    ['HidHide', '隔离原始 HID，避免游戏双输入', d.hidhide],
    ['VB-CABLE', '耳机 / 麦克风虚拟声卡', d.vbcable],
  ];
  let setup = '';
  if (driverSetup) {
    const s = driverSetup;
    if (s.installersAvailable && s.helperAvailable) {
      setup += `<div class="driver-setup-note is-ok">${icon('check', 13)}<span>驱动安装器已随包提供，无需联网下载；缺失项安装时会请求一次 UAC。</span></div>`;
    } else if (s.allReady) {
      setup += `<div class="driver-setup-note is-ok">${icon('check', 13)}<span>三项驱动已就绪，无需安装。</span></div>`;
    } else {
      const missingInstallers = s.missingInstallers || [];
      setup += `<div class="driver-setup-note is-warn">${icon('alert', 13)}<span>无法自动补齐：${escapeHtml(missingInstallers.length ? '缺少安装器 ' + missingInstallers.join('、') : '安装助手不可用')}。当前包没有把驱动安装器打进去，也没有下载器；请使用包含 tools/drivers/installers 的发行包。</span></div>`;
    }
    if (s.runtimeAvailable === false) {
      setup += `<div class="driver-setup-note is-warn">${icon('alert', 13)}<span>未找到运行期目录 <b>${escapeHtml(s.runtimeRoot || 'runtime')}</b>：请把运行时（stadiacast / Python / firmware_lab / tools）放到这个 <b>runtime</b> 文件夹（把运行时压缩包解压到这里即可），也可用 --runtime-dir 或 STADIAHUB_RUNTIME_DIR 指定。驱动可以安装，但无线接收端 / BLE 配网 / 有线桥接 / 固件工具都需要该目录。</span></div>`;
    }
  }
  host.innerHTML = rows
    .map(([name, detail, ok]) => `<div class="driver-item ${ok ? 'is-ok' : 'is-missing'}">
        <span class="driver-light"><i></i></span>
        <div><strong>${name}</strong><span>${detail}</span></div>
        <b class="mono">${ok ? 'READY' : 'MISSING'}</b>
      </div>`)
    .join('') + setup;
}

function renderDiagnostics(diag) {
  const host = document.getElementById('settings-diagnostics');
  if (!host) return;
  if (!diag) {
    host.innerHTML = `<div class="event-empty"><span class="event-empty-orb"></span><span>诊断暂不可用。</span></div>`;
    return;
  }
  const toolEntries = Object.entries(diag.tools || {});
  const presentCount = toolEntries.filter(([, v]) => v === true || v?.available === true).length;
  const rows = [
        ['APP', diag.version || getState().status.version || '0.5.5', ''],
    ['PRIVILEGE', diag.isElevated ? '管理员已确认' : '普通权限（按需 UAC）', diag.isElevated ? 'good' : ''],
    ['RUNTIME', diag.runtimeExists ? '运行环境已找到' : '未找到运行环境', diag.runtimeExists ? 'good' : 'warn'],
    ['XINPUT', diag.xinputFound ? 'xinput1_4 可用' : '未找到 XInput', diag.xinputFound ? 'good' : 'warn'],
    ['TOOLS', `${presentCount} / ${toolEntries.length || 0} 工具就绪`, presentCount > 0 ? 'good' : 'warn'],
    ['WEB ROOT', diag.webRootExists ? '静态资源已载入' : '静态资源缺失', diag.webRootExists ? 'good' : 'warn'],
  ];
  host.innerHTML = rows
    .map(([label, value, tone]) => `<div class="diag-row"><span>${escapeHtml(label)}</span><b class="${tone === 'warn' ? 'text-warn' : tone === 'good' ? 'text-good' : ''}">${escapeHtml(value)}</b></div>`)
    .join('');
  const versionEl = document.getElementById('about-version');
  if (versionEl && diag.version) versionEl.textContent = diag.version;
}

async function loadDiagnostics() {
  try {
    diagnosticsCache = await api.diagnostics();
    renderDiagnostics(diagnosticsCache);
  } catch (error) {
    diagnosticsCache = null;
    renderDiagnostics(null);
  }
}

async function copyDiagnostics() {
  if (!diagnosticsCache) await loadDiagnostics();
  if (!diagnosticsCache) {
    toast('没有可复制的诊断', { tone: 'warn' });
    return;
  }
  try {
    await navigator.clipboard.writeText(JSON.stringify(diagnosticsCache, null, 2));
    toast('诊断快照已复制', { tone: 'success', detail: '不包含 Wi-Fi 密码或代理节点凭据。' });
  } catch {
    toast('复制失败', { tone: 'warn', detail: '当前环境不允许写入剪贴板。' });
  }
}

export function mountSettings(root, ctx) {
  root.innerHTML = TEMPLATE;
  let disposed = false;
  const unsubs = [];
  let driverPollTimer = null;
  async function loadDriverSetup() {
    try {
      driverSetup = await api.driverStatus();
    } catch {
      driverSetup = null;
    }
    renderDrivers();
  }
  setControlsFromSettings();
  renderDrivers();
  unsubs.push(subscribe(() => {
    setControlsFromSettings();
    renderDrivers();
  }));
  loadDiagnostics();
  loadDriverSetup();

  async function updateSetting(key, value) {
    try {
      if (key === 'demoMode') {
        await api.setDemo(Boolean(value));
      }
      const result = await api.updateSettings({ [key]: value });
      const next = result?.settings || result;
      if (next && typeof next === 'object') setSettings(next);
      else setSettings({ ...getState().settings, [key]: value });
      toast('设置已保存', { tone: 'success', detail: key === 'demoMode' ? (value ? '演示信号已开启，所有实时读数标记为 DEMO。' : '已切回实体手柄信号。') : '' });
      if (key === 'demoMode') pushCommandLog({ text: value ? '开启演示信号' : '关闭演示信号', tone: 'info' });
    } catch (error) {
      toast('设置未保存', { tone: 'error', detail: error?.message || '本地服务未响应。' });
      await window.StadiaHubDebug?.refreshStatus?.();
      setControlsFromSettings();
    }
  }

  async function pollDriverInstall() {
    if (driverPollTimer) clearInterval(driverPollTimer);
    let ticks = 0;
    driverPollTimer = setInterval(async () => {
      ticks += 1;
      try {
          const status = await api.driverStatus();
          driverSetup = status;
        if (!status.installing) {
          clearInterval(driverPollTimer);
          driverPollTimer = null;
          await window.StadiaHubDebug?.refreshStatus?.();
          renderDrivers();
          const message = status.lastMessage || (status.allReady ? '驱动环境已就绪。' : '驱动安装已结束。');
          toast(status.allReady ? '驱动环境已就绪' : '驱动安装已结束', {
            tone: status.allReady ? 'success' : 'warn',
            detail: message,
          });
          pushCommandLog({ text: '驱动安装：' + message, tone: status.allReady ? 'success' : 'warn' });
        } else if (ticks === 1) {
          toast('等待驱动安装完成', { tone: 'info', detail: '请在 UAC / 安装窗口中确认，完成后会自动刷新。' });
        }
      } catch {
        /* transient while elevated installer runs */
      }
      if (ticks > 140) {
        clearInterval(driverPollTimer);
        driverPollTimer = null;
      }
    }, 2500);
  }

  async function handleInstallDrivers() {
    try {
      const current = await api.driverStatus();
      driverSetup = current;
      renderDrivers();
      if (current.allReady) {
        toast('驱动环境已就绪', { tone: 'success', detail: 'ViGEmBus / HidHide / VB-CABLE 均已安装，无需变更系统。' });
        pushCommandLog({ text: '检查驱动环境', tone: 'success', detail: '三项已就绪' });
        return;
      }
      const missing = current.missing || [];
      if (!current.helperAvailable || !current.installersAvailable) {
        const missingInstallers = current.missingInstallers || [];
        ctx.openModal({
          eyebrow: 'DRIVER SETUP UNAVAILABLE',
          title: '无法自动补齐驱动',
          tone: 'warn',
          body: `<p>当前包缺少驱动安装器或安装助手：<b>${escapeHtml(missingInstallers.join('、') || '安装助手不可用')}</b>。</p>
            <p>之前版本的“检查并补齐驱动”只会在本机已有官方安装器时运行，<b>没有下载功能</b>；如果没有这些安装器，就不会真正安装。</p>
            <p class="modal-callout">请使用包含随包安装器的 v0.5.2+ 发行包。若程序目录 / 同级的 <code>runtime</code> 文件夹也缺失，无线 / 有线接收端还需要补齐运行时资产。</p>`,
          actions: `<button class="btn btn-primary" data-modal-close>知道了</button>`,
        });
        pushCommandLog({ text: '驱动安装器缺失', tone: 'error', detail: missingInstallers.join('、') || 'helper missing' });
        return;
      }
      const modal = ctx.openModal({
        eyebrow: 'ELEVATED DRIVER SETUP',
        title: '补齐缺失驱动',
        tone: 'warn',
        body: `<p>检测到缺失：<b>${escapeHtml(missing.join('、') || '未知')}</b>。Hub 将执行以下受控操作：</p>
          <ul>
            <li>只安装缺失的官方驱动安装器；已就绪的驱动不会重装。</li>
            <li>安装器已随包提供（约 17MB），不需要联网下载。</li>
            <li>配置 HidHide 白名单与 cloak，避免原始 HID 造成双输入。</li>
            <li>不会添加自启动、不会创建桌面快捷方式、不会启动 Stadia 进程。</li>
            <li>需要你在 UAC 窗口确认；安装期间可能闪屏，完成后可能要求重启。</li>
          </ul>
          <p class="modal-callout">若取消 UAC，不会对系统做任何更改。</p>`,
        actions: `<button class="btn btn-ghost" data-modal-close>取消</button>
          <button class="btn btn-primary" data-driver-confirm>${icon('shield', 14)} 确认并请求管理员权限</button>`,
      });
      modal.querySelector('[data-driver-confirm]')?.addEventListener('click', async () => {
        ctx.closeModal();
        try {
          const result = await api.driversInstall();
          toast(result.ok ? '已请求管理员权限' : '无法启动驱动安装', {
            tone: result.ok ? 'info' : 'error',
            detail: result.message || result.detail || '',
          });
          pushCommandLog({ text: '请求补齐驱动', tone: result.ok ? 'info' : 'error', detail: result.message || '' });
          if (result.ok) await pollDriverInstall();
        } catch (error) {
          toast('驱动安装未启动', { tone: 'error', detail: error?.message || '请检查权限或安装器。' });
        }
      });
    } catch (error) {
      toast('驱动状态读取失败', { tone: 'error', detail: error?.message });
    }
  }

  root.addEventListener('change', async (event) => {
    const toggle = event.target.closest('[data-setting-toggle]');
    if (toggle) {
      const key = toggle.dataset.settingToggle;
      await updateSetting(key, toggle.checked);
      return;
    }
    const select = event.target.closest('[data-setting-select]');
    if (select) {
      const key = select.dataset.settingSelect;
      const value = key === 'telemetryRateHz' ? Number(select.value) : select.value;
      await updateSetting(key, value);
    }
  });

  async function onClick(event) {
    const demo = event.target.closest('[data-demo-toggle]');
    if (demo) {
      const next = !getState().settings.demoMode;
      await updateSetting('demoMode', next);
      return;
    }
    const choice = event.target.closest('[data-setting-choice] [data-choice]');
    if (choice) {
      const group = choice.closest('[data-setting-choice]');
      await updateSetting(group.dataset.settingChoice, choice.dataset.choice);
      return;
    }
    const action = event.target.closest('[data-settings-action]')?.dataset.settingsAction;
    if (!action) return;
    if (action === 'refresh-diagnostics') {
      await loadDiagnostics();
      toast('诊断快照已刷新', { tone: 'success' });
    } else if (action === 'install-drivers') {
      await handleInstallDrivers();
    } else if (action === 'copy-diagnostics') {
      await copyDiagnostics();
    } else if (action === 'goto-link') {
      ctx.navigate('link');
    }
  }
  root.addEventListener('click', onClick);
  unsubs.push(() => root.removeEventListener('click', onClick));

  return {
    cleanup() {
      disposed = true;
      if (driverPollTimer) clearInterval(driverPollTimer);
      unsubs.forEach((fn) => {
        try {
          fn();
        } catch {
          /* noop */
        }
      });
    },
  };
}
