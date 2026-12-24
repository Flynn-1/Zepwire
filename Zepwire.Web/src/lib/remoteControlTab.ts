function escapeHtml(value: string): string {
  return value
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;');
}

export function renderRemoteControlConnecting(tab: Window, targetName: string): void {
  const safeTargetName = escapeHtml(targetName);
  tab.document.write(`<!DOCTYPE html>
<html>
<head>
  <title>Connecting Remote Control - Zepwire</title>
  <style>
    body { background-color: black; margin: 0; padding: 0; font-family: -apple-system, BlinkMacSystemFont, "Segoe UI", Roboto, sans-serif; height: 100vh; width: 100vw; display: flex; align-items: center; justify-content: center; overflow: hidden; color: #f8fafc; }
    .background-layers { position: fixed; inset: 0; z-index: -1; }
    .background-layer-1 { position: absolute; width: 100%; height: 100%; background-image: radial-gradient(#fafafa 1%, transparent 2.8%); background-color: black; background-position: 0 0; background-size: 40px 40px; }
    .status-message { font-size: 1.1em; color: deepskyblue; white-space: nowrap; }
  </style>
</head>
<body>
  <div class="background-layers">
    <div class="background-layer-1"></div>
  </div>
  <div class="status-message">
    Connecting to ${safeTargetName}...
  </div>
</body>
</html>`);
  tab.document.close();
}

export function renderRemoteControlError(tab: Window, message: string): void {
  if (tab.closed) return;
  const doc = tab.document;
  doc.title = 'Remote Control Failed - Zepwire';

  const bg = doc.createElement('div');
  bg.className = 'background-layers';
  const bgLayer = doc.createElement('div');
  bgLayer.className = 'background-layer-1';
  bg.appendChild(bgLayer);

  const wrapper = doc.createElement('div');
  wrapper.style.cssText = 'display:flex;flex-direction:column;align-items:center;justify-content:center;text-align:center;max-width:440px;padding:0 24px;gap:12px;';

  const svgNS = 'http://www.w3.org/2000/svg';
  const icon = doc.createElementNS(svgNS, 'svg');
  icon.setAttribute('width', '28');
  icon.setAttribute('height', '28');
  icon.setAttribute('viewBox', '0 0 24 24');
  icon.setAttribute('fill', 'none');
  icon.setAttribute('stroke', '#f87171');
  icon.setAttribute('stroke-width', '2');
  icon.setAttribute('stroke-linecap', 'round');
  icon.setAttribute('stroke-linejoin', 'round');
  const circle = doc.createElementNS(svgNS, 'circle');
  circle.setAttribute('cx', '12');
  circle.setAttribute('cy', '12');
  circle.setAttribute('r', '10');
  const line1 = doc.createElementNS(svgNS, 'line');
  line1.setAttribute('x1', '12');
  line1.setAttribute('y1', '8');
  line1.setAttribute('x2', '12');
  line1.setAttribute('y2', '12');
  const line2 = doc.createElementNS(svgNS, 'line');
  line2.setAttribute('x1', '12');
  line2.setAttribute('y1', '16');
  line2.setAttribute('x2', '12.01');
  line2.setAttribute('y2', '16');
  icon.append(circle, line1, line2);

  const title = doc.createElement('div');
  title.textContent = 'Remote Control Failed';
  title.style.cssText = 'font-size:1.1em;font-weight:600;color:#f87171;';

  const text = doc.createElement('div');
  text.textContent = message;
  text.style.cssText = 'font-size:0.9em;color:#94a3b8;line-height:1.5;';

  const closeBtn = doc.createElement('button');
  closeBtn.textContent = 'Close Tab';
  closeBtn.style.cssText = 'margin-top:8px;background:#1e242c;border:1px solid #2d3748;color:#e2e8f0;padding:8px 18px;border-radius:6px;font-size:13px;font-weight:500;cursor:pointer;transition:background-color 0.15s ease,border-color 0.15s ease;';
  closeBtn.onmouseenter = () => {
    closeBtn.style.backgroundColor = '#28303a';
    closeBtn.style.borderColor = '#4a5568';
  };
  closeBtn.onmouseleave = () => {
    closeBtn.style.backgroundColor = '#1e242c';
    closeBtn.style.borderColor = '#2d3748';
  };
  closeBtn.onclick = () => tab.close();

  wrapper.append(icon, title, text, closeBtn);
  doc.body.replaceChildren(bg, wrapper);
}
