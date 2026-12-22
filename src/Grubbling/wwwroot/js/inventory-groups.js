import { element, problemFrom, row } from "./dom.js";
import { approveAll, approveGroup, dismissGroup } from "./inventory.js";

// The groups part of the inventory page. The server has sorted them (see InventoryFocus), so this only draws: the groups
// worth a look as cards, then the rest folded in one section, then the ones already decided. Each item is { index, group },
// and the index is what approve and dismiss send.

export function groupNodes(view, reload) {
  if (view.groupCount === 0) {
    return [];
  }

  const nodes = [groupsHead(view.openCount, reload)];
  nodes.push(...view.focus.map(item => groupCard(item, reload)));
  nodes.push(...restNodes(view.rest, reload));
  nodes.push(...view.decided.map(item => row(item.group.title, item.group.approved ? "Approved" : "Dismissed")));
  return nodes;
}

// Approve all covers every open group, the folded ones too, so the count is shown next to it.
function groupsHead(openCount, reload) {
  const head = element("div", "inventory-groups-head");
  head.append(element("p", "section-label", "Groups"));

  if (openCount > 0) {
    const button = element("button", "button button-filled", `Approve all ${openCount}`);
    button.type = "button";
    const feedback = element("div", "card-feedback");
    button.addEventListener("click", () => runChange([button], feedback, () => approveAll(), reload));
    head.append(button, feedback);
  }

  return head;
}

// A group waiting for the user shows everything needed to decide.
function groupCard(item, reload) {
  const group = item.group;
  const card = element("section", "inventory-group");
  card.append(element("h3", "inventory-title", group.title));

  if (group.area) {
    card.append(element("p", "muted", group.area));
  }

  card.append(element("p", "muted", group.entities.map(entity => entity.name).join(", ")));

  if (group.use) {
    card.append(element("p", "detail-line", group.use));
  }

  for (const line of suggestionLines(group.suggestion)) {
    card.append(element("p", "detail-line", line));
  }

  if (group.reason) {
    card.append(element("p", "muted", group.reason));
  }

  card.append(groupActions(item.index, reload));
  return card;
}

// The groups with only a name to suggest. Folded, because there are so many, and opened on click.
function restNodes(rest, reload) {
  if (rest.length === 0) {
    return [];
  }

  const section = element("details", "inventory-rest");
  section.append(element("summary", "inventory-rest-title", `${rest.length} more groups with only a name to suggest`));

  for (const item of rest) {
    section.append(restLine(item, reload));
  }

  return [section];
}

// One line: the title, the area and the nicknames, with the two buttons.
function restLine(item, reload) {
  const group = item.group;
  const details = [group.area, ...(group.suggestion.nicknames ?? [])].filter(text => text);

  const line = element("div", "inventory-rest-line");
  const text = element("div", "inventory-rest-text");
  text.append(element("span", "row-title", group.title));

  if (details.length > 0) {
    text.append(element("span", "muted", details.join(", ")));
  }

  line.append(text, groupActions(item.index, reload));
  return line;
}

function groupActions(index, reload) {
  const approve = element("button", "button button-filled", "Approve");
  approve.type = "button";
  const dismiss = element("button", "button", "Dismiss");
  dismiss.type = "button";
  const feedback = element("div", "card-feedback");

  approve.addEventListener("click", () => runChange([approve, dismiss], feedback, () => approveGroup(index), reload));
  dismiss.addEventListener("click", () => runChange([approve, dismiss], feedback, () => dismissGroup(index), reload));

  const actions = element("div", "actions");
  actions.append(approve, dismiss);

  const wrap = element("div");
  wrap.append(actions, feedback);
  return wrap;
}

// One line per field the AI suggests. A field with no suggestion has no line.
function suggestionLines(suggestion) {
  const lines = [];
  if (suggestion.room) {
    lines.push(`Room: ${suggestion.room}`);
  }

  if (suggestion.nicknames?.length) {
    lines.push(`Also called: ${suggestion.nicknames.join(", ")}`);
  }

  if (suggestion.canShift === true) {
    lines.push("Can run at another time");
  }

  if (suggestion.powerKw !== null && suggestion.powerKw !== undefined) {
    lines.push(`Draws ${suggestion.powerKw} kW`);
  }

  if (suggestion.isProtected === true) {
    lines.push("Protected: Grubbling will not switch it");
  }

  if (suggestion.note) {
    lines.push(`Note: ${suggestion.note}`);
  }

  return lines;
}

// One change, then the page is drawn again. The buttons wait while it runs, so one click sends one change. A refusal is
// shown under the buttons that were pressed.
export async function runChange(buttons, feedback, request, reload) {
  for (const button of buttons) {
    button.disabled = true;
  }

  feedback.replaceChildren();
  try {
    await request();
    await reload();
  } catch (error) {
    feedback.replaceChildren(problemFrom(error));
    for (const button of buttons) {
      button.disabled = false;
    }
  }
}
