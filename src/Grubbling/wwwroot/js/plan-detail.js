// The details of the selected item: what happens, the reason, the price in those hours beside the day's average, and who
// decided it.
import { element } from "./dom.js";
import { newestCheckLine } from "./goal-checks.js";
import { grubNode, kindOf } from "./grub.js";
import { compareWithDay } from "./price-math.js";
import { priceText } from "./chart-readout.js";
import { dayBounds, spokenWhen } from "./time-words.js";

export function detailNodes(item, { slots, unit, checks, nowMs }) {
  if (!item) {
    return [];
  }

  const nodes = [
    element("div", "muted", `${item.device}, ${spokenWhen(item, nowMs)}`),
    element("h3", "detail-title", item.title)
  ];
  if (item.reason) {
    nodes.push(element("p", "detail-reason", item.reason));
  }

  nodes.push(...compareNodes(item, slots, unit), deciderNode(item));
  const check = checks.get(item.instructionId);
  if (check) {
    nodes.push(newestCheckLine(check));
  }

  if (item.instructionId) {
    nodes.push(instructionLink(item.instructionId));
  }

  return nodes;
}

// Left out when a price is missing for the hours or the day. A single call has no hours to compare.
function compareNodes(item, slots, unit) {
  if (item.end === null) {
    return [];
  }

  const found = compareWithDay(slots, item, dayBounds(item.start));
  if (!found) {
    return [];
  }

  const top = Math.max(Math.abs(found.during), Math.abs(found.whole)) || 1;
  const box = element("div", "compare");
  box.append(
    compareRow("These hours", found.during, top, unit, "compare-during"),
    compareRow("Average that day", found.whole, top, unit, "compare-whole"),
    element("div", "compare-basis", found.basis)
  );
  return [box];
}

function compareRow(label, price, top, unit, className) {
  const row = element("div", `compare-row ${className}`);
  const text = element("div", "compare-text");
  text.append(element("span", "muted", label), element("strong", undefined, priceText(price, unit)));

  const bar = element("div", "compare-bar");
  bar.style.width = `${(Math.abs(price) / top) * 100}%`;
  row.append(text, bar);
  return row;
}

function deciderNode({ source }) {
  const node = element("div", "decider");
  if (source.type === "plan") {
    node.append(grubNode(kindOf({ job: "Plan" }), "awake", 32), deciderText("Day plan", "decided this"));
    return node;
  }

  const lead = source.type === "goal" ? "Goal" : "Instruction";
  node.append(grubNode("brand", "awake", 32), deciderText(source.name || lead, source.name ? `${lead.toLowerCase()}, planned by Grubbling` : "planned by Grubbling"));
  return node;
}

function deciderText(who, said) {
  const text = element("div");
  text.append(element("strong", undefined, who), element("div", "muted", said));
  return text;
}

function instructionLink(instructionId) {
  const link = element("a", "button", "See the instruction");
  link.href = `#instructions/all/${encodeURIComponent(instructionId)}`;
  link.dataset.key = "see-instruction";
  return link;
}
