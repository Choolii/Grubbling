// The parts of a handbook, grouped by what they do, with what each shows now. Such as "Measures the temperature:
// Termometer bastu 16.8 °C · Bastustuga temperatur 15.4 °C".
import { element } from "./dom.js";

export const ROLES = [
  { value: "controls", label: "Controls", help: "The device Grubbling switches or sets" },
  { value: "measures", label: "Measures the temperature", help: "Such as the thermometers that are its real thermostat" },
  { value: "shows_effect", label: "Shows whether it works", help: "Such as the power of its plug" },
  { value: "other", label: "Belongs to it", help: "Anything else, such as a door or a second heater" }
];

export function partGroups(parts, devices) {
  const node = element("div", "handbook-parts");
  for (const role of ROLES) {
    const inRole = parts.filter(part => part.role === role.value);
    if (inRole.length > 0) {
      node.append(groupRow(role.label, inRole, devices));
    }
  }

  return node;
}

function groupRow(label, parts, devices) {
  const row = element("div", "handbook-part-row");
  const list = element("div", "handbook-part-list");
  list.append(...parts.map(part => partChip(part, devices)));
  row.append(element("span", "handbook-role", label), list);
  return row;
}

// The name, and the state now when the home has the part. The entity id is in the tooltip.
function partChip(part, devices) {
  const device = devices.find(item => item.entityId === part.entityId);
  const chip = element("span", "handbook-part");
  chip.title = part.entityId;
  chip.append(element("span", "", device?.name || part.entityId));
  const now = device ? stateText(device) : "not in the home";
  chip.append(element("span", "handbook-part-state", now));
  return chip;
}

// A climate shows its mode and own temperature, a sensor its value and unit.
function stateText(device) {
  if (device.currentTemperature !== null && device.currentTemperature !== undefined) {
    return `${device.state} · ${device.currentTemperature} °C`;
  }

  return device.unit ? `${device.state} ${device.unit}` : device.state;
}
