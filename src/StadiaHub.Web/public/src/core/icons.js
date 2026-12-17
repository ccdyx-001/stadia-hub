/**
 * Tiny, dependency-free icon set. All glyphs are drawn on a 24×24 grid with
 * currentColor strokes so they inherit the surrounding visual language.
 */
const GLYPHS = {
  overview: '<rect x="3" y="3" width="7.5" height="9" rx="2"/><rect x="13.5" y="3" width="7.5" height="5.5" rx="2"/><rect x="13.5" y="12" width="7.5" height="9" rx="2"/><rect x="3" y="15.5" width="7.5" height="5.5" rx="2"/>',
  link: '<path d="M5.2 11.5a10.5 10.5 0 0 1 13.6 0"/><path d="M1.8 7.6a15.6 15.6 0 0 1 20.4 0"/><path d="M8.6 15.2a5.6 5.6 0 0 1 6.8 0"/><circle cx="12" cy="20" r="1.15" fill="currentColor" stroke="none"/>',
  lab: '<path d="M9 3h6"/><path d="M10 3v6.2L5.2 18a2.3 2.3 0 0 0 2 3.4h9.6a2.3 2.3 0 0 0 2-3.4L14 9.2V3"/><path d="M7.4 15h9.2"/>',
  firmware: '<rect x="6.5" y="6.5" width="11" height="11" rx="2.2"/><rect x="9.5" y="9.5" width="5" height="5" rx="1"/><path d="M9.5 2.5v4M14.5 2.5v4M9.5 17.5v4M14.5 17.5v4M2.5 9.5h4M2.5 14.5h4M17.5 9.5h4M17.5 14.5h4"/>',
  settings: '<path d="M4 7h10M18 7h2M4 17h2M10 17h10"/><circle cx="16" cy="7" r="2.2"/><circle cx="8" cy="17" r="2.2"/>',
  shield: '<path d="M12 22s8-3.7 8-10.3V5.2L12 2 4 5.2v6.5C4 18.3 12 22 12 22z"/><path d="m8.7 11.9 2.2 2.2 4.4-4.7"/>',
  spark: '<path d="M12 2.8 14 9l6 2-6 2-2 6.2L10 13l-6-2 6-2 2-6.2z"/><path d="m19 16 .8 2.2L22 19l-2.2.8L19 22l-.8-2.2L16 19l2.2-.8L19 16z"/>',
  wifi: '<path d="M2.5 8.2a15.5 15.5 0 0 1 19 0"/><path d="M5.4 11.8a10.8 10.8 0 0 1 13.2 0"/><path d="M8.3 15.4a6.1 6.1 0 0 1 7.4 0"/><circle cx="12" cy="19" r="1.1" fill="currentColor" stroke="none"/>',
  shieldOff: '<path d="M12 22s8-3.7 8-10.3V5.2L12 2 4 5.2v6.5C4 18.3 12 22 12 22z"/><path d="m9 9 6 6M15 9l-6 6"/>',
  battery: '<rect x="2.5" y="7" width="17" height="10" rx="2.5"/><path d="M22 10.5v3"/><path d="M6 10.5h4v3H6z" fill="currentColor" stroke="none"/>',
  activity: '<path d="M2.5 12h4l2.2-6.5 4.1 13 2.6-6.5h6.1"/>',
  rotate: '<path d="M20.5 8A9 9 0 1 0 21 15"/><path d="M20.5 3.5V8h-4.5"/>',
  arrowUpRight: '<path d="M7 17 17 7M8 7h9v9"/>',
  arrowRight: '<path d="M4 12h15M13 6l6 6-6 6"/>',
  chevronRight: '<path d="m9 5 7 7-7 7"/>',
  chevronDown: '<path d="m5 9 7 7 7-7"/>',
  play: '<path d="m8 5 11 7-11 7V5z" fill="currentColor" stroke="none"/>',
  power: '<path d="M12 2.5v8"/><path d="M6.3 5.9a8.5 8.5 0 1 0 11.4 0"/>',
  refresh: '<path d="M20.5 8A9 9 0 1 0 21 15"/><path d="M20.5 3.5V8h-4.5"/>',
  alert: '<path d="M10.3 3.4 2.2 17.2A2 2 0 0 0 4 20h16a2 2 0 0 0 1.8-2.8L13.7 3.4a2 2 0 0 0-3.4 0z"/><path d="M12 9v4.5"/><circle cx="12" cy="16.8" r=".9" fill="currentColor" stroke="none"/>',
  check: '<path d="m5 12.5 4.6 4.6L19 6.8"/>',
  close: '<path d="M6 6l12 12M18 6 6 18"/>',
  info: '<circle cx="12" cy="12" r="9.2"/><path d="M12 10.8V17"/><circle cx="12" cy="7.6" r=".9" fill="currentColor" stroke="none"/>',
  zap: '<path d="m13.2 2-9 12h6.2l-1 8 9.5-12.4h-6.4L13.2 2z"/>',
  crosshair: '<circle cx="12" cy="12" r="8.5"/><circle cx="12" cy="12" r="2.2"/><path d="M12 1.5v4M12 18.5v4M1.5 12h4M18.5 12h4"/>',
  download: '<path d="M12 3v12M7 10.5l5 5 5-5M4 20.5h16"/>',
  copy: '<rect x="8.5" y="8.5" width="11.5" height="11.5" rx="2.2"/><path d="M15.5 8.5v-3a2 2 0 0 0-2-2h-7a2 2 0 0 0-2 2v8a2 2 0 0 0 2 2h2"/>',
  usb: '<path d="M12 21V5M12 5 9 8M12 5l3 3"/><path d="M8 13H5.5a2 2 0 0 1-2-2v-1"/><path d="M16 13h2.5a2 2 0 0 0 2-2v-1"/><circle cx="12" cy="13" r="1.6"/><circle cx="3.5" cy="8" r="1.5"/><rect x="18.8" y="7" width="3.2" height="3.2" rx=".7"/>',
  bluetooth: '<path d="m7 7 10 10-5 4V3l5 4L7 17"/>',
  clock: '<circle cx="12" cy="12" r="9"/><path d="M12 6.8V12l3.3 2"/>',
  gauge: '<path d="M3.5 17.5a9.2 9.2 0 1 1 17 0"/><path d="m12 14 4.3-5.2"/><circle cx="12" cy="14" r="1.5"/>',
  terminal: '<rect x="2.8" y="4.2" width="18.4" height="15.6" rx="3"/><path d="m7 9 3 3-3 3M12.8 15H17"/>',
  monitor: '<rect x="2.5" y="3.5" width="19" height="13" rx="2.2"/><path d="M8 20.5h8M12 16.5v4"/>',
  radio: '<circle cx="12" cy="12" r="2"/><path d="M7.7 7.7a6.1 6.1 0 0 0 0 8.6M16.3 7.7a6.1 6.1 0 0 1 0 8.6M4.5 4.5a10.6 10.6 0 0 0 0 15M19.5 4.5a10.6 10.6 0 0 1 0 15"/>',
  lock: '<rect x="4.5" y="10" width="15" height="11" rx="2.5"/><path d="M8 10V7a4 4 0 0 1 8 0v3"/><circle cx="12" cy="15.3" r="1.1" fill="currentColor" stroke="none"/>',
  eye: '<path d="M2 12s3.7-6.5 10-6.5S22 12 22 12s-3.7 6.5-10 6.5S2 12 2 12z"/><circle cx="12" cy="12" r="2.6"/>',
  eyeOff: '<path d="M3 3l18 18"/><path d="M10.6 5.8c.5-.2 1-.3 1.4-.3 6.3 0 10 6.5 10 6.5a17 17 0 0 1-3.2 3.9M6.3 6.7A16.6 16.6 0 0 0 2 12s3.7 6.5 10 6.5c1.5 0 2.8-.3 4-.8"/><path d="M9.9 9.9a3 3 0 0 0 4.2 4.2"/>',
  minimize: '<path d="M5 12h14"/>',
  maximize: '<rect x="5" y="5" width="14" height="14" rx="2"/>',
  gamepad: '<path d="M7.2 7.5h9.6a4.6 4.6 0 0 1 4.4 5.8l-1 3.7a2.6 2.6 0 0 1-4.4 1.2l-1.8-1.9H9.9l-1.8 1.9a2.6 2.6 0 0 1-4.4-1.2l-1-3.7A4.6 4.6 0 0 1 7.2 7.5z"/><path d="M8 10v4M6 12h4"/><circle cx="15.5" cy="10.8" r=".9" fill="currentColor" stroke="none"/><circle cx="17.8" cy="13" r=".9" fill="currentColor" stroke="none"/>',
  sliders: '<path d="M4 6h9M17 6h3M4 12h3M11 12h9M4 18h11M19 18h1"/><circle cx="15" cy="6" r="2"/><circle cx="9" cy="12" r="2"/><circle cx="17" cy="18" r="2"/>',
  dot: '<circle cx="12" cy="12" r="4" fill="currentColor" stroke="none"/>',
};

export function icon(name, size = 18, strokeWidth = 1.7, className = '') {
  const glyph = GLYPHS[name] || GLYPHS.dot;
  return `<svg class="icon ${className}" width="${size}" height="${size}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="${strokeWidth}" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${glyph}</svg>`;
}

export function brandMark(size = 42) {
  return `<svg class="brand-mark" width="${size}" height="${size}" viewBox="0 0 48 48" fill="none" aria-hidden="true">
    <defs>
      <linearGradient id="brand-orbit" x1="7" y1="4" x2="42" y2="44" gradientUnits="userSpaceOnUse">
        <stop stop-color="#59ecff"/><stop offset=".52" stop-color="#7e8cff"/><stop offset="1" stop-color="#d27dff"/>
      </linearGradient>
      <filter id="brand-glow" x="-40%" y="-40%" width="180%" height="180%">
        <feGaussianBlur stdDeviation="1.6" result="b"/><feMerge><feMergeNode in="b"/><feMergeNode in="SourceGraphic"/></feMerge>
      </filter>
    </defs>
    <circle cx="24" cy="24" r="17" stroke="url(#brand-orbit)" stroke-width="2.5" stroke-linecap="round" stroke-dasharray="72 29" transform="rotate(-46 24 24)" filter="url(#brand-glow)"/>
    <path d="M15.4 24c2.1 0 3.2-5.1 5.5-5.1s2.7 10.1 5.2 10.1c2.1 0 3.1-7.1 4.6-7.1" stroke="#f0f8ff" stroke-width="2.7" stroke-linecap="round" stroke-linejoin="round"/>
    <circle cx="38.5" cy="15" r="2.4" fill="#63f1ff"/>
  </svg>`;
}
