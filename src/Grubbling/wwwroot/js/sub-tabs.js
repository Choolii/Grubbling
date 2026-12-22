import { element } from "./dom.js";

// The row of plain text items under a main tab, such as Goals or Reviews. Each item is a link to a hash, so the back
// button and a reload keep the choice. The chosen one is marked with aria-current, and the CSS gives it a surface.
export function fillSubTabs(nav, items, chosenKey) {
  nav.replaceChildren(...items.map(item => subTab(item, item.key === chosenKey)));
}

function subTab(item, chosen) {
  const link = element("a", "sub-tab", item.label);
  link.href = item.href;
  if (chosen) {
    link.setAttribute("aria-current", "page");
  }

  return link;
}
