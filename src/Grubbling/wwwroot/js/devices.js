import { getJson, putJson } from "./api.js";

// The Devices card in Settings saves one device's profile here. The API replaces the whole profile, so the caller sends all of it.
export function saveDevice(entityId, profile) {
  return putJson(`api/home/devices/${encodeURIComponent(entityId)}`, profile);
}

// Friendly names from Home Assistant. They are read once successfully per page load, so the Today refresh does not ask
// Home Assistant for every device again. Until they are read, the entity id is shown instead.
const names = new Map();
let namesLoaded = false;

// The request in flight, if any. A second caller waits for the same request instead of starting another.
let pendingLoad = null;

export function loadDeviceNames() {
  if (namesLoaded) {
    return Promise.resolve();
  }

  if (!pendingLoad) {
    pendingLoad = readDeviceNames().finally(() => {
      pendingLoad = null;
    });
  }

  return pendingLoad;
}

async function readDeviceNames() {
  try {
    const home = await getJson("api/home");
    for (const device of allDevices(home)) {
      names.set(device.entityId, device.name);
    }

    namesLoaded = true;
  } catch (error) {
    // Not fatal: the cards still work with entity ids. The next refresh tries again.
    console.error("Could not read device names. Showing entity ids instead.", error);
  }
}

export function nameOf(entityId) {
  if (!entityId) {
    return "";
  }

  return names.get(entityId) || entityId;
}

// Every device in the home, in rooms and without one. The rooms come first, as the API lists them.
export function allDevices(home) {
  const inRooms = home.rooms.flatMap(room => room.devices);
  return [...inRooms, ...home.unassigned];
}
