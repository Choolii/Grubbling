// The Home tab fills again every 30 seconds. swap() leaves a part alone when nothing in it changed, so focus, ticked boxes
// and scrolling stay as they are. When it did change, the focus and the ticks are put back on the same controls.

// Returns false when the part already showed the same thing, and nothing was touched.
export function swap(container, nodes) {
  const next = container.cloneNode(false);
  next.append(...nodes);
  if (container.isEqualNode(next)) {
    return false;
  }

  const focused = focusedIn(container);
  const ticked = [...container.querySelectorAll("input[type=checkbox][data-key]:checked")].map(box => box.dataset.key);

  container.replaceChildren(...next.childNodes);

  tick(container, ticked);
  if (focused) {
    sameControl(container, focused)?.focus({ preventScroll: true });
  }

  return true;
}

// What is needed to find the focused control again: its key, or else its text and which one of that text it was.
function focusedIn(container) {
  const active = document.activeElement;
  if (!active || active === container || !container.contains(active)) {
    return null;
  }

  const name = nameOfControl(active);
  return { name, index: controlsNamed(container, name).indexOf(active) };
}

function sameControl(container, focused) {
  return controlsNamed(container, focused.name)[focused.index];
}

function controlsNamed(container, name) {
  const controls = container.querySelectorAll("a, button, input, select, summary, [tabindex]");
  return [...controls].filter(control => nameOfControl(control) === name);
}

function nameOfControl(control) {
  return `${control.tagName} ${control.dataset.key ?? control.textContent}`;
}

function tick(container, keys) {
  for (const box of container.querySelectorAll("input[type=checkbox][data-key]")) {
    box.checked = keys.includes(box.dataset.key);
  }
}
