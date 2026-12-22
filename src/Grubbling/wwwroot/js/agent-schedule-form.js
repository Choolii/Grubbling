// The "When it runs" part of the agent form: one row for each time, with its days and a × button. The server keeps at most six.
import { element } from "./dom.js";
import { textInput } from "./form-fields.js";
import { capitalized } from "./agent-text.js";

const MAX_TIMES = 6;
const WEEK = ["mon", "tue", "wed", "thu", "fri", "sat", "sun"];
const NEW_TIME = { at: "07:00", days: null };

// The rows are read when the form is saved. A row with no day chosen means every day, so its days are sent as null.
export function scheduleEditor(entries) {
  const list = element("div", "schedule-list");
  const addButton = element("button", "button schedule-add", "Add a time");
  addButton.type = "button";

  const rows = [];
  const node = element("div");
  node.append(list, addButton);

  // The button stops at the limit, so the form cannot send more times than the server takes.
  function refresh() {
    addButton.disabled = rows.length >= MAX_TIMES;
  }

  function addRow(entry) {
    const row = scheduleRow(entry, () => removeRow(row));
    rows.push(row);
    list.append(row.node);
    refresh();
  }

  function removeRow(row) {
    rows.splice(rows.indexOf(row), 1);
    row.node.remove();
    refresh();
  }

  entries.forEach(addRow);
  addButton.addEventListener("click", () => addRow(NEW_TIME));

  return {
    node,
    read: () => rows.map(row => row.read())
  };
}

function scheduleRow(entry, onRemove) {
  const node = element("div", "schedule-row");
  const time = textInput("time", entry.at);
  time.setAttribute("aria-label", "Time");

  const days = element("div", "day-toggles");
  const toggles = WEEK.map(day => dayToggle(day, (entry.days ?? []).includes(day)));
  days.append(...toggles.map(toggle => toggle.button));

  const remove = element("button", "button button-danger schedule-remove", "×");
  remove.type = "button";
  remove.setAttribute("aria-label", "Remove this time");
  remove.addEventListener("click", onRemove);

  node.append(time, days, remove);
  return {
    node,
    read: () => ({ at: time.value, days: chosenDays(toggles) })
  };
}

function dayToggle(day, on) {
  const button = element("button", "day-toggle", capitalized(day));
  button.type = "button";
  button.setAttribute("aria-label", capitalized(day));
  button.setAttribute("aria-pressed", String(on));
  button.addEventListener("click", () => {
    button.setAttribute("aria-pressed", String(button.getAttribute("aria-pressed") !== "true"));
  });

  return { day, button };
}

// The days in week order. None chosen is null, which means every day.
function chosenDays(toggles) {
  const days = toggles
    .filter(toggle => toggle.button.getAttribute("aria-pressed") === "true")
    .map(toggle => toggle.day);

  return days.length === 0 ? null : days;
}
