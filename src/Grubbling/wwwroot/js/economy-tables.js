import { element } from "./dom.js";
import { countText, moneyText } from "./economy-format.js";

// The usage tables, by job and by model. The server sorts them largest first.
export function fillUsage(bodyId, groups, currency, emptyText = "No AI calls in this period yet.") {
  const body = document.getElementById(bodyId);
  if (groups.length === 0) {
    body.replaceChildren(element("p", "muted", emptyText));
    return;
  }

  const headers = ["Name", "Calls", "Failed", "Tokens in", "Tokens out", "Cost"];
  const rows = groups.map(group => [
    group.name,
    countText(group.calls),
    countText(group.failed),
    countText(group.promptTokens),
    countText(group.completionTokens),
    moneyText(group.cost, currency, "unknown")
  ]);
  body.replaceChildren(table(headers, rows));
}

// The goals that saved something in the period. A check without a figure is said in words under the table.
export function fillGoals(goals, currency) {
  const body = document.getElementById("economy-goals");
  const nodes = [];
  if (goals.perGoal.length === 0) {
    nodes.push(element("p", "muted", "No goal checks in this period yet."));
  } else {
    const rows = goals.perGoal.map(goal => [
      goal.name,
      moneyText(goal.saved, currency, "no figure yet"),
      countText(goal.checks)
    ]);
    nodes.push(table(["Goal", "Saved", "Checks"], rows));
  }

  if (goals.withoutFigure > 0) {
    nodes.push(element("p", "muted", withoutFigureText(goals.withoutFigure)));
  }

  body.replaceChildren(...nodes);
}

function withoutFigureText(count) {
  const checks = count === 1 ? "1 check had" : `${countText(count)} checks had`;
  return `${checks} no figure: the device's power is not known.`;
}

// A plain table. Every cell is text, so nothing from the AI or the user is read as HTML.
export function table(headers, rows) {
  const wrapper = element("div", "economy-table-wrap");
  const node = element("table", "economy-table");

  const head = element("thead");
  const headRow = element("tr");
  headRow.append(...headers.map(text => element("th", null, text)));
  head.append(headRow);

  const body = element("tbody");
  body.append(...rows.map(cells => rowOf(cells, headers)));
  node.append(head, body);
  wrapper.append(node);
  return wrapper;
}

// Each cell carries its column's name, which a phone shows beside the value instead of the header row.
function rowOf(cells, headers) {
  const line = element("tr");
  cells.forEach((text, index) => {
    const cell = element("td", null, text);
    cell.dataset.label = headers[index];
    line.append(cell);
  });
  return line;
}
