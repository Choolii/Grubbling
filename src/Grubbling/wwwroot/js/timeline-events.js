// The list of the Timeline: one node per event, with its time, a symbol and colour for its type, the title and the reason.
// A node opens its details when its title is pressed. Identical events in a row fold into one node with a count, and only
// the page folds them: the copied text and the AI still see every event.
import { chip, element } from "./dom.js";
import { formatClock } from "./time.js";
import { priceStrip } from "./timeline-strip.js";

// One symbol per type. A check shows a tick or a cross instead, so a missed deadline reads at a glance.
const TYPE_SYMBOLS = {
  decision: "◆",
  action: "●",
  rule: "↻",
  manual: "✎",
  price: "◐",
  device: "⏻",
  problem: "!",
  review: "≡",
  info: "◎"
};

export function timelineNodes(events, prices) {
  return foldRepeats(events).map(group => eventNode(group, prices));
}

// Consecutive events with the same type, title and reason are one group. The first event stands for the group.
function foldRepeats(events) {
  const groups = [];
  for (const event of events) {
    const last = groups[groups.length - 1];
    if (last && sameEvent(last.event, event)) {
      last.count += 1;
    } else {
      groups.push({ event, count: 1 });
    }
  }

  return groups;
}

function sameEvent(first, second) {
  return first.type === second.type && first.title === second.title && first.why === second.why;
}

function eventNode({ event, count }, prices) {
  const node = element("li", `tl-event tl-tint-${event.tint}`);
  node.append(element("time", "tl-time", formatClock(new Date(event.timeUtc))));
  node.append(symbolNode(event));
  node.append(bodyNode(event, count, prices));
  return node;
}

function symbolNode(event) {
  const dot = element("span", `tl-dot tl-type-${event.type}`, symbolOf(event));
  dot.setAttribute("aria-hidden", "true");
  return dot;
}

function symbolOf(event) {
  if (event.type === "check") {
    return event.tint === "good" ? "✓" : "✗";
  }

  return TYPE_SYMBOLS[event.type] ?? "•";
}

// The title and the reason. With details, they open the panel when pressed, and the price strip sits between them.
function bodyNode(event, count, prices) {
  const body = element("div", "tl-content");
  const panel = event.details.length > 0 ? detailsPanel(event.details) : null;
  body.append(panel ? toggleFor(event, count, panel) : textNodes(event, count));

  // A plan with no run has no blocks, so there is nothing to highlight on a strip.
  const strip = event.blocks?.length > 0 ? priceStrip(prices, event.blocks) : null;
  if (strip) {
    body.append(strip);
  }

  if (panel) {
    body.append(panel);
  }

  return body;
}

// The button holds only text, so nothing interactive sits inside it.
function toggleFor(event, count, panel) {
  const toggle = element("button", "tl-toggle");
  toggle.type = "button";
  toggle.setAttribute("aria-expanded", "false");
  toggle.append(textNodes(event, count));
  toggle.addEventListener("click", () => {
    const open = toggle.getAttribute("aria-expanded") === "true";
    toggle.setAttribute("aria-expanded", String(!open));
    panel.hidden = open;
  });

  return toggle;
}

function textNodes(event, count) {
  const text = element("span", "tl-text");
  const title = element("span", "tl-title", event.title);
  if (count > 1) {
    title.append(" ", chip(`×${count}`, "neutral"));
  }

  text.append(title, element("span", "tl-why", event.why));
  return text;
}

function detailsPanel(details) {
  const list = element("dl", "tl-details");
  list.hidden = true;
  for (const detail of details) {
    list.append(element("dt", "tl-label", detail.label), element("dd", "tl-value", detail.value));
  }

  return list;
}
