// One lane per device under the price bars, with a block for each thing that is planned. A block is a button: pressing it
// shows why, in the details under the chart.
import { element } from "./dom.js";
import { isOnAxis, percentOf, place } from "./chart-axis.js";
import { spokenWhen } from "./time-words.js";

export function laneNodes(items, axis, { selectedKey, nowMs, onPick }) {
  const lanes = new Map();
  for (const item of items.filter(item => isOnAxis(item, axis))) {
    if (!lanes.has(item.entityId)) {
      lanes.set(item.entityId, []);
    }

    lanes.get(item.entityId).push(item);
  }

  return [...lanes.values()].map(list => laneNode(list, axis, { selectedKey, nowMs, onPick }));
}

function laneNode(items, axis, options) {
  const lane = element("div", "lane");
  lane.append(element("div", "lane-name", items[0].device));

  const track = element("div", "lane-track");
  track.append(...items.map(item => blockNode(item, axis, options)));
  lane.append(track);
  return lane;
}

function blockNode(item, axis, { selectedKey, nowMs, onPick }) {
  const node = element("button", `block block-${item.direction}`);
  node.type = "button";
  node.dataset.key = `block:${item.key}`;
  node.setAttribute("aria-label", `${item.device}: ${item.what}, ${spokenWhen(item, nowMs)}`);
  node.setAttribute("aria-pressed", String(item.key === selectedKey));
  node.addEventListener("click", () => onPick(item.key));

  if (item.point) {
    node.classList.add("block-point");
    node.style.left = `${percentOf(item.start, axis)}%`;
    return node;
  }

  place(node, item.start, item.end ?? axis.end, axis);
  node.classList.toggle("is-past", item.end !== null && item.end <= nowMs);
  if (item.label) {
    node.append(element("span", "block-label", item.label));
  }

  return node;
}

// A setting is written inside its block only when it fits. The width depends on the screen, so it is measured on the page.
export function fitBlockLabels(container) {
  for (const label of container.querySelectorAll(".block-label")) {
    label.classList.remove("is-hidden");
    label.classList.toggle("is-hidden", label.scrollWidth > label.parentElement.clientWidth - 4);
  }
}
