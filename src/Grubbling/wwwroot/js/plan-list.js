// "What is decided": every planned block and call in time order, each a row that shows its reason when pressed. Under it,
// folded, what has already passed, what the plan left out and what would make it plan again.
import { element } from "./dom.js";
import { fold } from "./fold.js";
import { isOver } from "./plan-items.js";
import { dayWord, hoursText } from "./time-words.js";

export function decidedNodes(items, { dayPlan, selectedKey, nowMs, nameOf, onPick }) {
  const ahead = items.filter(item => !isOver(item, nowMs));
  const passed = items.filter(item => isOver(item, nowMs));
  const row = item => itemRow(item, { selectedKey, nowMs, onPick });

  const nodes = [element("h3", "plan-heading", "What is decided")];
  if (ahead.length === 0) {
    nodes.push(element("p", "muted", "Nothing planned yet."));
  } else {
    nodes.push(...ahead.map(row));
  }

  if (passed.length > 0) {
    nodes.push(fold("passed", `Already passed (${passed.length})`, passed.map(row)));
  }

  nodes.push(...leftOutNodes(dayPlan), ...watchNodes(dayPlan, nameOf));
  return nodes;
}

function itemRow(item, { selectedKey, nowMs, onPick }) {
  const row = element("button", "decided-row");
  row.type = "button";
  row.dataset.key = `row:${item.key}`;
  row.setAttribute("aria-pressed", String(item.key === selectedKey));
  row.addEventListener("click", () => onPick(item.key, { fromList: true }));

  const when = element("span", "decided-when");
  when.append(element("span", undefined, dayWord(item.start, nowMs)), element("span", undefined, hoursText(item)));

  const what = element("span", "decided-what");
  what.append(element("strong", undefined, item.device), ` ${item.what}`);
  if (item.preview) {
    what.append(element("span", "chip chip-neutral", "Preview"));
  }

  row.append(when, what);
  return row;
}

function leftOutNodes(dayPlan) {
  const struck = dayPlan?.struck ?? [];
  if (struck.length === 0) {
    return [];
  }

  const lines = struck.map(strike => noteLine(strike.summary, strike.reason));
  return [fold("left-out", `Left out of the plan (${struck.length})`, lines)];
}

function watchNodes(dayPlan, nameOf) {
  const watch = dayPlan?.watch ?? [];
  if (watch.length === 0) {
    return [];
  }

  const lines = watch.map(item => noteLine(`${nameOf(item.entityId)} ${limitText(item)}`, item.reason));
  return [fold("watch", `What would change the plan (${watch.length})`, lines)];
}

function limitText({ below, above }) {
  const words = [];
  if (below !== null && below !== undefined) {
    words.push(`below ${below}`);
  }

  if (above !== null && above !== undefined) {
    words.push(`above ${above}`);
  }

  return words.join(" or ");
}

function noteLine(title, reason) {
  const line = element("div", "plan-note");
  line.append(element("div", undefined, title), element("div", "muted", reason));
  return line;
}
