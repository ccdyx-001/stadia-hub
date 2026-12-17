import { icon } from './icons.js';

/**
 * Route table — the single source of truth for navigation and page headers.
 * Each feature module is loaded lazily by `main.js` through this table.
 */
export const ROUTES = [
  {
    id: 'overview',
    index: '01',
    path: '/overview',
    label: '主控台',
    icon: 'overview',
    eyebrow: 'MISSION CONTROL',
    title: '主控台',
    subtitle: '手柄、链路与代理共存的实时作战视图',
  },
  {
    id: 'link',
    index: '02',
    path: '/link',
    label: '连接中心',
    icon: 'link',
    eyebrow: 'LINK OPERATIONS',
    title: '连接中心',
    subtitle: '跟着 4 步连接无线手柄；或插 USB 直接使用',
  },
  {
    id: 'lab',
    index: '03',
    path: '/lab',
    label: '输入实验室',
    icon: 'lab',
    eyebrow: 'INPUT LABORATORY',
    title: '输入实验室',
    subtitle: '逐键、摇杆、扳机、回报周期与响应观测',
  },
  {
    id: 'firmware',
    index: '04',
    path: '/firmware',
    label: '固件工坊',
    icon: 'firmware',
    eyebrow: 'FIRMWARE FOUNDRY',
    title: '固件工坊',
    subtitle: '从开箱验机到双模高刷固件的受控流程',
  },
  {
    id: 'settings',
    index: '05',
    path: '/settings',
    label: '设置',
    icon: 'settings',
    eyebrow: 'SYSTEM PREFERENCES',
    title: '设置',
    subtitle: '外观、信号源、启动与数据管理',
  },
];

export function routeFromHash(hash = window.location.hash) {
  const path = (hash || '').replace(/^#/, '').split('?')[0] || '/overview';
  return ROUTES.find((r) => r.path === path) || ROUTES[0];
}

export function navigate(routeId, { replace = false } = {}) {
  const route = ROUTES.find((r) => r.id === routeId) || ROUTES[0];
  const nextHash = `#${route.path}`;
  if (window.location.hash === nextHash) return;
  if (replace) {
    history.replaceState(null, '', nextHash);
    window.dispatchEvent(new HashChangeEvent('hashchange'));
  } else {
    window.location.hash = nextHash;
  }
}

export function navigationMarkup() {
  return ROUTES.map(
    (r) => `
      <a class="nav-item" data-nav="${r.id}" href="#${r.path}">
        <span class="nav-icon">${icon(r.icon, 18, 1.75)}</span>
        <span class="nav-label">${r.label}</span>
        <span class="nav-index">${r.index}</span>
      </a>`
  ).join('');
}
