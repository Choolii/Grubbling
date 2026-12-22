// The Handbooks page under Settings. A handbook ties together things that work as one, such as a heat pump, the
// thermometers that are its real thermostat and the plug that shows whether it heats, and says what to keep in mind
// about them. "#settings/handbooks" is the list, "new" the form for a new one, and an id opens one handbook.
import { getJson } from "./api.js";
import { button, element, problemFrom } from "./dom.js";
import { allDevices } from "./devices.js";
import { handbookEditor } from "./handbook-editor.js";
import { notesBlock } from "./handbook-notes.js";
import { partGroups } from "./handbook-parts.js";

const LIST_HASH = "#settings/handbooks";

export async function handbooksStatus() {
  const handbooks = await getJson("api/handbooks");
  if (handbooks.length === 0) {
    return "None yet";
  }

  return handbooks.length === 1 ? "1 handbook" : `${handbooks.length} handbooks`;
}

export async function showHandbooks(rest) {
  const body = document.getElementById("handbooks-body");
  body.replaceChildren(element("p", "muted", "Loading…"));
  try {
    const [handbooks, devices] = await Promise.all([getJson("api/handbooks"), readDevices()]);
    body.replaceChildren(viewFor(rest, handbooks, devices));
  } catch (error) {
    body.replaceChildren(problemFrom(error));
  }
}

// The home's devices give the names and what each shows now. Without them the page still works, with entity ids.
async function readDevices() {
  try {
    return allDevices(await getJson("api/home"));
  } catch (error) {
    console.error("Could not read the home. Showing entity ids instead.", error);
    return [];
  }
}

function viewFor(rest, handbooks, devices) {
  const id = rest ? decodeURIComponent(rest) : null;
  if (id === "new") {
    return handbookEditor(null, devices, saved => { location.hash = `${LIST_HASH}/${encodeURIComponent(saved.id)}`; });
  }

  const handbook = id ? handbooks.find(item => item.id === id) : null;
  if (id && !handbook) {
    return element("p", "notice notice-error", "This handbook is gone.");
  }

  return handbook ? handbookView(handbook, devices) : listView(handbooks, devices);
}

function listView(handbooks, devices) {
  const node = element("div", "handbook-list");
  node.append(element("p", "form-help",
    "A handbook ties together devices and sensors that work as one, and says what to keep in mind about them. " +
    "The day plan, new instructions and the agents read it."));

  if (handbooks.length === 0) {
    node.append(element("p", "muted", "No handbooks yet."));
  }

  node.append(...handbooks.map(handbook => listRow(handbook, devices)));
  node.append(button("New handbook", () => { location.hash = `${LIST_HASH}/new`; }));
  return node;
}

// "Sauna heat pump · 4 parts · 3 lines", with the parts' names under it.
function listRow(handbook, devices) {
  const link = element("a", "handbook-row");
  link.href = `${LIST_HASH}/${encodeURIComponent(handbook.id)}`;
  const counts = `${handbook.parts.length} parts · ${handbook.notes.length} lines`;
  const names = handbook.parts.map(part => nameIn(devices, part.entityId)).join(", ");
  link.append(element("div", "row-title", handbook.name), element("div", "row-secondary", `${counts} — ${names}`));
  return link;
}

// One handbook: its parts by role, with what each shows now, then the lines to keep in mind. "Edit" opens the form in place.
function handbookView(handbook, devices) {
  const node = element("div", "handbook-view");
  const header = element("div", "handbook-header");
  const edit = button("Edit parts", () => {
    node.replaceChildren(handbookEditor(handbook, devices, () => showHandbooks(handbook.id)));
  });
  header.append(element("h3", "handbook-name", handbook.name), edit);

  node.append(element("a", "back-link", "‹ Handbooks"), header, partGroups(handbook.parts, devices), notesBlock(handbook));
  node.firstChild.href = LIST_HASH;
  return node;
}

function nameIn(devices, entityId) {
  return devices.find(device => device.entityId === entityId)?.name || entityId;
}
