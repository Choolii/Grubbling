// "What is saved": the recorder's writes grouped by device, the biggest first, with what each one costs and the choices
// for it. A device opens to show its entities. For a device or one entity the user can keep everything, stop saving its
// history (a line in configuration.yaml, see storage-exclude.js), or ask to disable it (approved under "Waiting for
// your answer"). An entity the home needs is never offered: its reason is shown instead.
import { postJson } from "./api.js";
import { button, chip, element } from "./dom.js";
import { excludeBox } from "./storage-exclude.js";

// A row in the recorder's database, with its share of the index, is about this many bytes. It is a rough figure, so the
// page says "about".
const BYTES_PER_ROW = 250;

// The devices shown before "Show all".
const FIRST_DEVICES = 15;

export function savedPanel(entities, onRequested) {
  const panel = element("div", "storage-section storage-saved");
  const total = entities.reduce((sum, item) => sum + (item.recorderPerDay ?? 0), 0);
  const groups = groupsOf(entities);
  const exclude = excludeBox(BYTES_PER_ROW);

  panel.append(
    element("h3", "storage-heading", "What is saved"),
    choicesHelp(),
    listOf(groups, total, exclude, onRequested),
    exclude.node);

  return panel;
}

// The four choices in plain words, once, above the list.
function choicesHelp() {
  const list = element("dl", "storage-choices");
  const items = [
    ["Keep everything", "Every change is saved. Graphs and history work, and the disk fills by the amount shown."],
    ["Stop saving history", "The entity keeps working and shows its value now, but no history is saved. Needs a line in configuration.yaml and a restart."],
    ["Disable", "The entity is switched off in Home Assistant: no value, no history. You approve it first."],
    ["Clear old history", "Deletes the history already saved, in the table further down. New changes are still saved."]
  ];

  for (const [term, text] of items) {
    list.append(element("dt", "", term), element("dd", "muted", text));
  }

  return list;
}

function listOf(groups, total, exclude, onRequested) {
  const list = element("div", "storage-devices");
  const rows = groups.map(group => deviceNode(group, total, exclude, onRequested));
  list.append(...rows.slice(0, FIRST_DEVICES));

  if (rows.length > FIRST_DEVICES) {
    const more = button(`Show all ${rows.length} devices`, () => {
      more.replaceWith(...rows.slice(FIRST_DEVICES));
    });
    list.append(more);
  }

  return list;
}

// One device, or one entity that has no device. The entities with a count come first, the most writes first.
function groupsOf(entities) {
  const byKey = new Map();
  for (const item of entities) {
    const key = item.device || item.entityId;
    if (!byKey.has(key)) {
      byKey.set(key, { name: item.device || item.entityId, entities: [] });
    }

    byKey.get(key).entities.push(item);
  }

  const groups = [...byKey.values()];
  for (const group of groups) {
    group.entities.sort((first, second) => writesOf(second) - writesOf(first));
    group.perDay = group.entities.reduce((sum, item) => sum + writesOf(item), 0);
  }

  return groups
    .filter(group => group.perDay > 0)
    .sort((first, second) => second.perDay - first.perDay);
}

function deviceNode(group, total, exclude, onRequested) {
  const node = element("details", "storage-device");
  const summary = element("summary", "storage-device-row");
  const free = group.entities.filter(isFree);

  summary.append(
    nameBlock(group.name, `${group.entities.length} ${group.entities.length === 1 ? "entity" : "entities"}`),
    costBlock(group.perDay, total),
    neededChip(group.entities.length - free.length));

  const actions = element("div", "storage-device-actions");
  if (free.length > 0) {
    actions.append(
      button("Stop saving history", () => exclude.add(free)),
      requestButton("Ask to disable", free, onRequested));
  }

  const entities = element("div", "storage-entities");
  entities.append(...group.entities.filter(item => writesOf(item) > 0).map(item => entityRow(item, exclude, onRequested)));

  node.append(summary, actions, entities);
  return node;
}

function entityRow(item, exclude, onRequested) {
  const row = element("div", "storage-entity");
  row.append(nameBlock(item.entityId, item.state ? `now: ${item.state}` : ""), costBlock(writesOf(item), null));

  const side = element("div", "storage-entity-actions");
  if (isFree(item)) {
    side.append(
      button("Stop saving history", () => exclude.add([item])),
      requestButton("Ask to disable", [item], onRequested));
  } else {
    const needed = chip("Needed", "primary");
    needed.title = item.neededBy;
    side.append(needed);
  }

  row.append(side);
  return row;
}

function nameBlock(title, secondary) {
  const block = element("div", "storage-name");
  block.append(element("div", "row-title", title), element("div", "row-secondary", secondary));
  return block;
}

// "a value every 11 s · about 2.0 MB a day · 8% of all". The share is left out for one entity in an open device.
function costBlock(perDay, total) {
  const parts = [everyText(perDay), `about ${megabytes(perDay)} MB a day`];
  if (total) {
    parts.push(`${Math.round((perDay / total) * 100)}% of all`);
  }

  const block = element("div", "storage-cost", parts.join(" · "));
  if (total) {
    const bar = element("div", "storage-bar");
    bar.style.setProperty("--share", `${Math.max(1, Math.round((perDay / total) * 100))}%`);
    block.append(bar);
  }

  return block;
}

// How often a value is saved, as the user thinks of it: "every 11 s", "every 4 min", "every 2 h".
function everyText(perDay) {
  const seconds = 86400 / perDay;
  if (seconds < 90) {
    return `a value every ${Math.max(1, Math.round(seconds))} s`;
  }

  if (seconds < 5400) {
    return `a value every ${Math.round(seconds / 60)} min`;
  }

  return `a value every ${Math.round(seconds / 3600)} h`;
}

function megabytes(perDay) {
  return ((perDay * BYTES_PER_ROW) / 1_000_000).toFixed(1);
}

function neededChip(count) {
  if (count === 0) {
    return element("span");
  }

  return chip(count === 1 ? "1 needed" : `${count} needed`, "primary");
}

// One approval request per entity, the same as the table's button. The user approves them under "Waiting for your answer".
function requestButton(label, items, onRequested) {
  const node = button(label, async () => {
    node.disabled = true;
    const results = await Promise.allSettled(items.map(item => postJson("api/storage/disable", { entityId: item.entityId })));
    const failed = results.filter(result => result.status === "rejected").length;
    node.textContent = failed === 0 ? "Asked" : `${failed} could not be asked`;
    onRequested();
  });

  return node;
}

function isFree(item) {
  return !item.neededBy;
}

function writesOf(item) {
  return item.recorderPerDay ?? 0;
}
