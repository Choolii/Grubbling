// One member of the crew on the list: its character, its name, and a few lines about it.
import { element } from "./dom.js";
import { grubNode } from "./grub.js";

// With an href the whole card is a link. Without one it is a plain card, which may hold its own button.
export function crewCard({ href, kind, mood = "awake", name, side, lines }) {
  const card = element(href ? "a" : "div", "crew-card");
  if (href) {
    card.href = href;
  }

  const head = element("div", "crew-head");
  head.append(grubNode(kind, mood, 48), element("span", "crew-name", name));
  if (side) {
    head.append(side);
  }

  card.append(head, ...lines.filter(line => line !== null));
  return card;
}

export function crewLine(className, text) {
  return text ? element("p", className, text) : null;
}
