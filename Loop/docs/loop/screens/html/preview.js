// Small preview runtime for the Loop screens. For viewing only; not app code.
class DCLogic {
  constructor(props) { this.props = props || {}; this.state = {}; }
  setState(s) { Object.assign(this.state, s); if (this._draw) this._draw(); }
}
document.addEventListener('DOMContentLoaded', () => {
  const root = document.querySelector('x-dc');
  const script = document.querySelector('script[data-dc-script]');
  const defs = JSON.parse(script.getAttribute('data-props') || '{}'), props = {};
  for (const k in defs) if (defs[k] && defs[k].default !== undefined) props[k] = defs[k].default;
  const Component = new Function('DCLogic', script.textContent + '\nreturn Component;')(DCLogic);
  const app = new Component(props);
  const WHOLE = /^\{\{\s*([\w.$]+)\s*\}\}$/;
  const get = (p, scope) => p === 'true' ? true : p === 'false' ? false : p.split('.').reduce((o, k) => o == null ? o : o[k], scope);
  const fill = (t, scope) => t.replace(/\{\{\s*([\w.$]+)\s*\}\}/g, (_, p) => { const v = get(p, scope); return v == null ? '' : v; });
  // build(node) returns { el, update(scope) }; elements persist so transitions run
  function build(n) {
    if (n.nodeType === 3) { const t = n.nodeValue, el = document.createTextNode(t); return { el, update: t.includes('{{') ? (s) => { const v = fill(t, s); if (el.nodeValue !== v) el.nodeValue = v; } : () => {} }; }
    if (n.nodeType !== 1) return { el: document.createComment(''), update() {} };
    const tag = n.localName;
    if (tag === 'sc-if' || tag === 'sc-for') {
      const el = document.createElement('span'); el.style.display = 'contents';
      const src = [...n.childNodes], path = n.getAttribute(tag === 'sc-if' ? 'value' : 'list').match(WHOLE)[1], as = n.getAttribute('as');
      let rows = [];
      return { el, update(s) {
        const v = get(path, s), list = tag === 'sc-if' ? (v ? [null] : []) : (v || []);
        while (rows.length > list.length) rows.pop().forEach((c) => c.el.remove());
        while (rows.length < list.length) { const r = src.map(build); r.forEach((c) => el.appendChild(c.el)); rows.push(r); }
        rows.forEach((r, i) => { const sc = as ? { ...s, [as]: list[i], $index: i } : s; r.forEach((c) => c.update(sc)); });
      } };
    }
    const el = n.cloneNode(false), dyn = [];
    for (const a of [...n.attributes]) {
      if (!a.value.includes('{{')) continue;
      el.removeAttribute(a.name); const m = a.value.match(WHOLE);
      if (a.name.startsWith('on')) { const type = a.name === 'onchange' ? 'input' : a.name.slice(2); let fn; el.addEventListener(type, (e) => fn && fn(e)); dyn.push((s) => { fn = get(m[1], s); }); }
      else if (a.name === 'value') dyn.push((s) => { const v = fill(a.value, s); if (el.value !== v) el.value = v; });
      else if (a.name === 'disabled') dyn.push((s) => { el.disabled = !!get(m[1], s); });
      else dyn.push((s) => { const v = fill(a.value, s); if (el.getAttribute(a.name) !== v) el.setAttribute(a.name, v); });
    }
    const kids = [...n.childNodes].map(build); kids.forEach((k) => el.appendChild(k.el));
    return { el, update(s) { dyn.forEach((f) => f(s)); kids.forEach((k) => k.update(s)); } };
  }
  const parts = [...root.childNodes].filter((n) => n.nodeType === 1).map(build);
  root.replaceChildren(...parts.map((p) => p.el));
  const draw = () => { const v = app.renderVals(); parts.forEach((p) => p.update(v)); };
  app._draw = draw; draw();
  if (app.componentDidMount) app.componentDidMount();
});
