import { postJson } from "./api.js";
import { element } from "./dom.js";

// The table of every entity, with a filter above each column, for clearing old history or picking many at once. On a
// narrow screen each row is drawn as a small card, so no column is cut off (see storage.css).

// The columns of the table, in order. Each one has a filter box above it. The names are the fields the endpoint sends.
const columns = ["entityId", "kind", "area", "device", "state", "recorderPerDay", "influxPerDay", "neededBy"];

// The header text where the field name is not what the user should read.
const headers = {
  entityId: "Entity",
  recorderPerDay: "Recorder rows/day",
  influxPerDay: "InfluxDB points/day",
  neededBy: "Needed by"
};

const NUMBERS = new Set(["recorderPerDay", "influxPerDay"]);

// A filter box is narrow, so these two are shorter there than in the header.
const SHORT_NAMES = { recorderPerDay: "rows/day", influxPerDay: "points/day" };

// The days of history a purge keeps when the user does not change it.
const DEFAULT_KEEP_DAYS = 7;

// Builds the table once. Typing in a filter only redraws the rows, so the box keeps its focus.
export function entityTable(entities, root) {
  const filters = Object.fromEntries(columns.map(name => [name, ""]));
  const selected = new Set();
  entities = [...entities].sort(byMostWrites);
  const count = element("span", "muted");
  const status = element("p", "muted");
  const body = document.createElement("tbody");
  const selectAll = document.createElement("input");
  selectAll.type = "checkbox";
  selectAll.setAttribute("aria-label", "Select all shown");
  const tools = element("div", "actions storage-tools");
  let visible = entities;

  function drawRows() {
    visible = entities.filter(item => matches(item, filters));
    body.replaceChildren(...visible.map(item => rowOf(item, selected, updateCount)));
    updateCount();
  }

  // Ticks or unticks every shown row that can be picked. A needed entity is skipped, as it cannot be selected.
  selectAll.addEventListener("change", () => {
    for (const item of visible.filter(canSelect)) {
      if (selectAll.checked) {
        selected.add(item.entityId);
      } else {
        selected.delete(item.entityId);
      }
    }

    drawRows();
  });

  function updateCount() {
    count.textContent = `${visible.length} shown · ${selected.size} selected`;
    // On a phone the buttons follow the thumb while something is selected.
    tools.classList.toggle("storage-tools-active", selected.size > 0);

    const pickable = visible.filter(canSelect);
    const ticked = pickable.filter(item => selected.has(item.entityId)).length;
    selectAll.checked = pickable.length > 0 && ticked === pickable.length;
    selectAll.indeterminate = ticked > 0 && ticked < pickable.length;
  }

  const grid = element("table", "storage-grid");
  grid.append(tableHead(filters, drawRows, selectAll), body);

  const keepDays = keepDaysInput();
  tools.append(
    requestButton("Ask to disable selected", selected, status, drawRows, entityId => postJson("api/storage/disable", { entityId })),
    requestButton("Ask to clear old history of selected", selected, status, drawRows, entityId =>
      postJson("api/storage/purge", { entityId, keepDays: keepDays.valueAsNumber })),
    keepDaysLabel(keepDays)
  );

  const scroll = element("div", "storage-scroll");
  scroll.append(grid);

  root.replaceChildren(element("h3", "storage-heading", "All entities"), count, scroll, status, tools);
  drawRows();
}

// Asks for each selected entity in turn. A refused one, such as a needed entity, keeps its tick and its reason is shown.
function requestButton(label, selected, status, redraw, send) {
  const button = element("button", "button button-filled", label);
  button.type = "button";
  button.addEventListener("click", async () => {
    button.disabled = true;
    const failures = [];
    for (const entityId of [...selected]) {
      try {
        await send(entityId);
        selected.delete(entityId);
      } catch (error) {
        failures.push(`${entityId}: ${error.message}`);
      }
    }

    button.disabled = false;
    status.textContent = failures.length > 0
      ? failures.join(" · ")
      : "Requests sent one at a time. Each one waits for the user's approval.";
    redraw();
  });
  return button;
}

// The number of days a purge keeps. The purge request is refused when it is out of range, and the server says why.
function keepDaysInput() {
  const input = document.createElement("input");
  input.type = "number";
  input.min = "2";
  input.max = "365";
  input.step = "1";
  input.value = String(DEFAULT_KEEP_DAYS);
  input.className = "field keep-days-input";
  input.setAttribute("aria-label", "Days of history to keep");
  return input;
}

function keepDaysLabel(input) {
  const label = element("label", "muted", "when clearing, keep the last (days) ");
  label.append(input);
  return label;
}

// The biggest writers first, because they are the ones worth a look. A missing count goes last.
function byMostWrites(first, second) {
  return (second.recorderPerDay ?? -1) - (first.recorderPerDay ?? -1);
}

function matches(item, filters) {
  return columns.every(name => textOf(item[name]).toLowerCase().includes(filters[name].toLowerCase()));
}

function canSelect(item) {
  return !item.neededBy;
}

function tableHead(filters, onFilter, selectAll) {
  const head = document.createElement("thead");

  const names = document.createElement("tr");
  const selectCell = document.createElement("th");
  selectCell.append(checkLabel(selectAll, "Select all shown"));
  names.append(selectCell);
  for (const name of columns) {
    names.append(element("th", "", titleOf(name)));
  }

  const filterRow = document.createElement("tr");
  filterRow.append(document.createElement("th"));
  for (const name of columns) {
    filterRow.append(filterCell(name, filters, onFilter));
  }

  head.append(names, filterRow);
  return head;
}

function filterCell(name, filters, onFilter) {
  const cell = document.createElement("th");
  const input = document.createElement("input");
  input.type = "search";
  input.className = "field";
  input.placeholder = `Filter ${SHORT_NAMES[name] ?? titleOf(name).toLowerCase()}`;
  input.value = filters[name];
  input.setAttribute("aria-label", `Filter ${titleOf(name)}`);
  input.addEventListener("input", () => {
    filters[name] = input.value;
    onFilter();
  });

  cell.append(input);
  return cell;
}

function rowOf(item, selected, onChange) {
  const row = document.createElement("tr");
  row.append(checkCell(item, selected, onChange));
  for (const name of columns) {
    const cell = element("td", NUMBERS.has(name) ? "storage-number" : "", textOf(item[name]));
    cell.dataset.label = titleOf(name);
    row.append(cell);
  }

  return row;
}

// A needed entity cannot be picked. Its reason is the tooltip, so the user sees why.
function checkCell(item, selected, onChange) {
  const cell = document.createElement("td");
  const check = document.createElement("input");
  check.type = "checkbox";
  check.setAttribute("aria-label", `Select ${item.entityId}`);
  check.checked = selected.has(item.entityId);

  if (!canSelect(item)) {
    check.disabled = true;
    cell.title = item.neededBy;
  }

  check.addEventListener("change", () => {
    if (check.checked) {
      selected.add(item.entityId);
    } else {
      selected.delete(item.entityId);
    }

    onChange();
  });

  cell.append(checkLabel(check));
  return cell;
}

function titleOf(name) {
  const title = headers[name] ?? name;
  return title[0].toUpperCase() + title.slice(1);
}

// A box inside its label, so a thumb has more than the small box to hit. The words show on a phone only.
function checkLabel(box, words) {
  const label = element("label", "storage-check");
  label.append(box);
  if (words) {
    label.append(element("span", "storage-check-words", words));
  }

  return label;
}

// A missing value, such as a recorder that could not be read, shows as nothing rather than as 0.
function textOf(value) {
  if (value === null || value === undefined) {
    return "";
  }

  return String(value);
}
