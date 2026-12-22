import { getJson } from "./api.js";
import { chip, element, problemFrom, row } from "./dom.js";
import { allDevices } from "./devices.js";
import { deviceForm } from "./device-form.js";
import { deviceSearch } from "./device-search.js";

// The Devices page of Settings. At first it lists the devices that ready and active instructions use, and the devices
// the user taught something, such as by approving the inventory's suggestions. "Show all devices"
// lists every device that can be controlled, grouped by room. Edit opens a form under the device's row.
// A link from a goal warning names one device in the hash, as #settings/devices/<entity id>. That device's row is shown,
// with its form open.

// Only these statuses use their devices. A draft that is not ready yet has not been switched on.
const USING_STATUSES = new Set(["ready", "active"]);

// Sensors report on a device but cannot switch it, so they are left out of the list of all devices.
const SENSOR_DOMAINS = new Set(["sensor", "binary_sensor"]);

// The home and the instructions as they were last loaded. A toggle redraws from them without asking Home Assistant again.
let loaded = null;

// The form that is open, if any. Only one is open at a time.
let openForm = null;

// Kept between visits, so the choice stays while the user moves around the app.
let showAll = false;

// Called each time the Devices page is shown. entityId names a device to focus, or is "" for none.
export async function showDeviceSettings(entityId) {
  try {
    loaded = await loadDevices();
    if (entityId && !usedEntityIds(loaded.instructions).includes(entityId)) {
      showAll = true;
    }

    drawCard();
    focusDevice(entityId);
  } catch (error) {
    showProblem(error);
  }
}

// The line under Devices in the Settings index: how many devices the instructions use, and how many of those have no
// power draw set. Only devices that exist in Home Assistant are counted, the same as the card lists them.
export async function devicesStatus() {
  const { home, instructions } = await loadDevices();
  const inUse = usedEntityIds(instructions);
  const used = allDevices(home).filter(device => inUse.includes(device.entityId));
  const withoutPower = used.filter(device => (device.profile?.powerKw ?? null) === null).length;
  return `${used.length} in use · ${withoutPower} without power draw`;
}

// After a save the card is read again, but no form is opened again.
async function reloadDevices() {
  try {
    loaded = await loadDevices();
    drawCard();
  } catch (error) {
    showProblem(error);
  }
}

async function loadDevices() {
  const [home, instructions] = await Promise.all([getJson("api/home"), getJson("api/instructions")]);
  return { home, instructions };
}

function showProblem(error) {
  document.getElementById("device-body").replaceChildren(problemFrom(error));
}

// Scrolls to the device's row and opens its form. A device with no row, such as one that is not in Home Assistant,
// is left alone.
function focusDevice(entityId) {
  if (!entityId) {
    return;
  }

  const wrapper = findRow(entityId);
  if (wrapper === null) {
    return;
  }

  wrapper.scrollIntoView({ block: "center" });
  openDeviceForm(wrapper, deviceOf(entityId));
}

function findRow(entityId) {
  return document.querySelector(`#device-body [data-entity-id="${CSS.escape(entityId)}"]`);
}

function deviceOf(entityId) {
  return allDevices(loaded.home).find(device => device.entityId === entityId);
}

function drawCard() {
  const body = document.getElementById("device-body");
  openForm = null;

  const list = element("div", "device-list");
  list.append(...(showAll ? allDevicesNodes(loaded.home) : usedDeviceNodes()));
  body.replaceChildren(showAllToggle(), ...deviceSearch(list), list);
}

// The devices of ready and active instructions, then the devices the user taught something. Each one is listed once.
function usedDeviceNodes() {
  const devices = allDevices(loaded.home);
  const ids = [...usedEntityIds(loaded.instructions)];
  for (const device of devices) {
    if (isTaught(device) && !ids.includes(device.entityId)) {
      ids.push(device.entityId);
    }
  }

  const shown = ids
    .map(entityId => devices.find(candidate => candidate.entityId === entityId))
    .filter(device => device);

  if (shown.length === 0) {
    return [element("p", "muted", "No instruction uses a device yet, and none has settings. Show all devices to set one up.")];
  }

  return shown.map(deviceRow);
}

// True when the user set anything on the device's profile, by hand or by approving a suggestion.
function isTaught(device) {
  const profile = device.profile;
  if (!profile) {
    return false;
  }

  return (profile.nicknames?.length ?? 0) > 0
    || Boolean(profile.room)
    || profile.canShift === true
    || profile.powerKw != null
    || profile.isProtected != null
    || profile.agentsMayAct === true
    || Boolean(profile.notes);
}

// The goal's device, the adjustment's device, and the device of each rule action, from the instructions that are ready
// or active.
function usedEntityIds(instructions) {
  const ids = [];
  for (const instruction of instructions) {
    if (!USING_STATUSES.has(instruction.status)) {
      continue;
    }

    for (const entityId of targetsOf(instruction)) {
      if (entityId && !ids.includes(entityId)) {
        ids.push(entityId);
      }
    }
  }

  return ids;
}

function targetsOf(instruction) {
  if (instruction.goal) {
    return [instruction.goal.entityId];
  }

  if (instruction.adjustment) {
    return [instruction.adjustment.entityId];
  }

  return (instruction.rule?.actions ?? []).map(action => action.entityId);
}

// Every controllable device, grouped by room as the API groups them. The devices without a room come last.
function allDevicesNodes(home) {
  const nodes = [];
  for (const room of home.rooms) {
    nodes.push(...roomNodes(room.name, room.devices));
  }

  nodes.push(...roomNodes("No room", home.unassigned));
  if (nodes.length === 0) {
    return [element("p", "muted", "No controllable devices found in Home Assistant.")];
  }

  return nodes;
}

// A room heading and its devices. A room with no controllable device gets no heading.
function roomNodes(title, devices) {
  const controllable = devices.filter(device => !SENSOR_DOMAINS.has(device.domain));
  if (controllable.length === 0) {
    return [];
  }

  return [element("h3", "device-room", title), ...controllable.map(deviceRow)];
}

// One device: the friendly name, then the entity id and room, the chips for what the user set, and Edit.
function deviceRow(device) {
  const wrapper = element("div", "device");
  wrapper.dataset.entityId = device.entityId;

  const edit = element("button", "button", "Edit");
  edit.type = "button";
  edit.setAttribute("aria-label", `Edit ${device.name}`);
  edit.addEventListener("click", () => openDeviceForm(wrapper, device));

  // The chips sit under the name, so Edit keeps its place at the right on a narrow phone too.
  const line = row(device.name, detailText(device), edit);
  const chips = element("div", "device-chips");
  chips.append(...chipsOf(device));
  line.querySelector(".row-main").append(chips);
  wrapper.append(line);
  return wrapper;
}

// The entity id, and the room when there is one. The room is the user's, or Home Assistant's area.
function detailText(device) {
  if (!device.room) {
    return device.entityId;
  }

  return `${device.entityId} · ${device.room}`;
}

// Chips for what is set. Protected shows for any protected device, whether the user set it or the domain did.
function chipsOf(device) {
  const chips = [];
  if (device.profile?.canShift) {
    chips.push(chip("Shiftable", "primary"));
  }

  const powerKw = device.profile?.powerKw ?? null;
  if (powerKw !== null) {
    chips.push(chip(`${powerKw} kW`, "neutral"));
  }

  if (device.isProtected) {
    chips.push(chip("Protected", "warning"));
  }

  // The agents' right is shown on the list, so the user sees which devices agents may switch without asking.
  if (device.profile?.agentsMayAct) {
    chips.push(chip("Agents act", "primary"));
  }

  return chips;
}

// Opens the form under one device's row. Opening another device's form closes the one that is open.
function openDeviceForm(wrapper, device) {
  closeOpenForm();

  const form = deviceForm(device, { saved: reloadDevices, cancel: closeOpenForm });
  wrapper.append(form);
  openForm = form;
  form.querySelector("input").focus();
}

function closeOpenForm() {
  openForm?.remove();
  openForm = null;
}

function showAllToggle() {
  const label = element("label", "check-row");
  const box = element("input");
  box.type = "checkbox";
  box.checked = showAll;
  box.addEventListener("change", () => {
    showAll = box.checked;
    drawCard();
  });

  label.append(box, element("span", null, "Show all devices"));
  return label;
}
