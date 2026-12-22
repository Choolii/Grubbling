// The "Or when something happens" part of the agent form: one row for each event, with the fields its kind needs. The
// server keeps at most six. The device field suggests the home's devices when the home can give them, and is plain text otherwise.
import { element } from "./dom.js";
import { labelled, numberOrNull, selectInput, textInput } from "./form-fields.js";
import { GRUBBLING_EVENT_WORDS } from "./agent-text.js";

const MAX_EVENTS = 6;
const DEVICE_LIST_ID = "agent-device-ids";
const NEW_EVENT = { kind: "state", entityId: null, to: null, above: null, below: null, forMinutes: null, event: null, agentId: null };
const AGENT_DONE = "agent_done";

const KIND_OPTIONS = [
  { value: "state", label: "A device changes" },
  { value: "automation", label: "An automation runs" },
  { value: "grubbling", label: "Grubbling notices" }
];

const GRUBBLING_OPTIONS = Object.entries(GRUBBLING_EVENT_WORDS).map(([value, label]) => ({ value, label }));

// The rows are read when the form is saved. A row that is not of a kind sends its other fields as null.
// The agents are the other saved agents, for "another agent finished a run". The agent being edited is not one of them.
export function eventEditor(entries, devices, agents) {
  const list = element("div", "schedule-list");
  const addButton = element("button", "button schedule-add", "Add an event");
  addButton.type = "button";

  const rows = [];
  const node = element("div");
  node.append(deviceSuggestions(devices), list, addButton);

  // The button stops at the limit, so the form cannot send more events than the server takes.
  function refresh() {
    addButton.disabled = rows.length >= MAX_EVENTS;
  }

  function addRow(entry) {
    const row = eventRow(entry, agents, () => removeRow(row));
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
  addButton.addEventListener("click", () => addRow(NEW_EVENT));

  return {
    node,
    read: () => rows.map(row => row.read())
  };
}

// The list the device field suggests from. Its options are the devices' names as text, with the entity id as the value.
function deviceSuggestions(devices) {
  const list = element("datalist");
  list.id = DEVICE_LIST_ID;
  for (const device of devices) {
    const option = element("option", null, device.name || device.entityId);
    option.value = device.entityId;
    list.append(option);
  }

  return list;
}

function eventRow(entry, agents, onRemove) {
  const node = element("div", "event-row");
  const parts = eventParts(entry, agents);

  parts.kind.addEventListener("change", () => showFieldsOf(parts, parts.kind.value));
  parts.grubblingSelect.addEventListener("change", () => showFieldsOf(parts, parts.kind.value));
  showFieldsOf(parts, entry.kind);

  const remove = element("button", "button button-danger schedule-remove", "×");
  remove.type = "button";
  remove.setAttribute("aria-label", "Remove this event");
  remove.addEventListener("click", onRemove);

  node.append(parts.kind, parts.deviceFields, parts.automationField, parts.grubblingField, parts.agentField, remove);
  return {
    node,
    read: () => readEvent(parts)
  };
}

// Every input is made once, and the kind decides which of them is shown.
function eventParts(entry, agents) {
  const deviceInput = textInput("text", entry.entityId ?? "", "sensor.bastustuga_temperature");
  deviceInput.setAttribute("list", DEVICE_LIST_ID);
  deviceInput.setAttribute("aria-label", "Device");

  const becomes = textInput("text", entry.to ?? "", "heat");
  const above = textInput("number", numberText(entry.above), "");
  const below = textInput("number", numberText(entry.below), "");
  const minutes = textInput("number", numberText(entry.forMinutes), "10");

  const automationInput = textInput("text", entry.kind === "automation" ? entry.entityId ?? "" : "", "automation.ac_bastu");
  automationInput.setAttribute("aria-label", "Automation");

  const grubblingSelect = selectInput(GRUBBLING_OPTIONS, entry.event ?? GRUBBLING_OPTIONS[0].value);
  grubblingSelect.setAttribute("aria-label", "Grubbling notice");

  const agentSelect = selectInput(agentOptions(agents, entry.agentId), entry.agentId ?? "");
  agentSelect.setAttribute("aria-label", "Agent that finishes");

  const deviceFields = element("div", "event-fields");
  deviceFields.append(
    labelled("Device", deviceInput),
    labelled("Becomes", becomes, "A state such as heat or on. Leave it empty for any change."),
    labelled("Goes above", above),
    labelled("Goes below", below),
    labelled("For at least (minutes)", minutes, "Leave it empty to start at once.")
  );

  const kind = selectInput(KIND_OPTIONS, entry.kind);
  kind.setAttribute("aria-label", "What starts the agent");

  return {
    kind,
    deviceFields,
    automationField: labelled("Automation", automationInput, "The automation's entity id, such as automation.ac_bastu."),
    grubblingField: labelled("Grubbling notice", grubblingSelect),
    agentField: labelled("Agent that finishes", agentSelect, "The agent whose finished run starts this one."),
    deviceInput,
    becomes,
    above,
    below,
    minutes,
    automationInput,
    grubblingSelect,
    agentSelect
  };
}

// The other agents by name. An agent that is no longer saved keeps its place, so the form does not quietly drop it.
function agentOptions(agents, currentId) {
  const options = [{ value: "", label: "Pick an agent" }, ...agents.map(agent => ({ value: agent.id, label: agent.name }))];
  if (currentId && !agents.some(agent => agent.id === currentId)) {
    options.push({ value: currentId, label: "(missing agent)" });
  }

  return options;
}

// Only the fields of the chosen kind are shown, so a row never looks as if it asks for more than it uses.
// The agent is asked for only by "another agent finished a run".
function showFieldsOf(parts, kind) {
  parts.deviceFields.hidden = kind !== "state";
  parts.automationField.hidden = kind !== "automation";
  parts.grubblingField.hidden = kind !== "grubbling";
  parts.agentField.hidden = kind !== "grubbling" || parts.grubblingSelect.value !== AGENT_DONE;
}

// The fields of the row's kind, and null for the rest. An empty "becomes" means any change, so it is sent as null.
function readEvent(parts) {
  const kind = parts.kind.value;
  if (kind === "automation") {
    return { ...NEW_EVENT, kind, entityId: parts.automationInput.value.trim() };
  }

  if (kind === "grubbling") {
    const event = parts.grubblingSelect.value;
    const agentId = event === AGENT_DONE ? parts.agentSelect.value || null : null;
    return { ...NEW_EVENT, kind, event, agentId };
  }

  return {
    ...NEW_EVENT,
    kind,
    entityId: parts.deviceInput.value.trim(),
    to: blankToNull(parts.becomes.value),
    above: numberOrNull(parts.above.value),
    below: numberOrNull(parts.below.value),
    forMinutes: numberOrNull(parts.minutes.value)
  };
}

function numberText(value) {
  return value === null || value === undefined ? "" : String(value);
}

function blankToNull(text) {
  const trimmed = text.trim();
  return trimmed === "" ? null : trimmed;
}
