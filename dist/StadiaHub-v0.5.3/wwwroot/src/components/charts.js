/** Small, dependency-free SVG chart helpers. They update the path in place to
 *  stay light enough for live telemetry (15–30FPS is more than enough). */

export function smoothPath(values, width, height, padding = 4, domain = null) {
  if (!values.length) return '';
  const clean = values.map((v) => (Number.isFinite(Number(v)) ? Number(v) : 0));
  let min = domain?.min ?? Math.min(...clean);
  let max = domain?.max ?? Math.max(...clean);
  if (max - min < 1e-6) {
    max += 1;
    min -= 1;
  }
  const plotW = width - padding * 2;
  const plotH = height - padding * 2;
  const points = clean.map((v, index) => {
    const x = padding + (index / Math.max(1, clean.length - 1)) * plotW;
    const y = padding + (1 - (v - min) / (max - min)) * plotH;
    return [x, y];
  });
  if (points.length === 1) return `M ${points[0][0].toFixed(2)} ${points[0][1].toFixed(2)}`;
  let d = `M ${points[0][0].toFixed(2)} ${points[0][1].toFixed(2)}`;
  for (let i = 1; i < points.length; i += 1) {
    const [px, py] = points[i - 1];
    const [cx, cy] = points[i];
    const mx = (px + cx) / 2;
    d += ` C ${mx.toFixed(2)} ${py.toFixed(2)}, ${mx.toFixed(2)} ${cy.toFixed(2)}, ${cx.toFixed(2)} ${cy.toFixed(2)}`;
  }
  return d;
}

export function areaPath(values, width, height, padding = 4, domain = null) {
  const line = smoothPath(values, width, height, padding, domain);
  if (!line) return '';
  const baseline = height - padding;
  return `${line} L ${width - padding} ${baseline} L ${padding} ${baseline} Z`;
}

export function sparklineMarkup(values, opts = {}) {
  const { width = 180, height = 46, color = 'var(--cyan)', showArea = true, domain = null } = opts;
  const line = smoothPath(values, width, height, 4, domain);
  const area = showArea ? areaPath(values, width, height, 4, domain) : '';
  return `<svg class="sparkline" viewBox="0 0 ${width} ${height}" preserveAspectRatio="none" aria-hidden="true">
    ${area ? `<path class="spark-area" d="${area}" fill="${color}" opacity=".10"/>` : ''}
    <path class="spark-line" d="${line || `M 4 ${height - 4}`}" fill="none" stroke="${color}" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"/>
  </svg>`;
}

export function updateSparkline(svg, values, opts = {}) {
  if (!svg) return;
  const width = opts.width ?? Number(svg.getAttribute('viewBox')?.split(' ')[2]) ?? 180;
  const height = opts.height ?? Number(svg.getAttribute('viewBox')?.split(' ')[3]) ?? 46;
  const line = svg.querySelector('.spark-line');
  const area = svg.querySelector('.spark-area');
  if (line) line.setAttribute('d', smoothPath(values, width, height, 4, opts.domain) || `M 4 ${height - 4}`);
  if (area) area.setAttribute('d', areaPath(values, width, height, 4, opts.domain));
}

export function ringMarkup(percent, { size = 64, stroke = 4, color = 'var(--cyan)', track = 'rgba(140,170,210,.12)' } = {}) {
  const radius = (size - stroke) / 2;
  const circumference = 2 * Math.PI * radius;
  const normalized = Math.max(0, Math.min(1, percent / 100));
  return `<svg class="ring" width="${size}" height="${size}" viewBox="0 0 ${size} ${size}" aria-hidden="true">
    <circle cx="${size / 2}" cy="${size / 2}" r="${radius}" fill="none" stroke="${track}" stroke-width="${stroke}"/>
    <circle class="ring-value" cx="${size / 2}" cy="${size / 2}" r="${radius}" fill="none" stroke="${color}" stroke-width="${stroke}" stroke-linecap="round"
      stroke-dasharray="${circumference}" stroke-dashoffset="${circumference * (1 - normalized)}" transform="rotate(-90 ${size / 2} ${size / 2})"/>
  </svg>`;
}

export function updateRing(container, percent) {
  const value = container?.querySelector?.('.ring-value');
  if (!value) return;
  const circumference = Number(value.getAttribute('stroke-dasharray')) || 0;
  const normalized = Math.max(0, Math.min(1, percent / 100));
  value.setAttribute('stroke-dashoffset', String(circumference * (1 - normalized)));
}
