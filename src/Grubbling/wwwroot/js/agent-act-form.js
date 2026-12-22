// The "Act in the home" part of the agent form. It shows while an act tool is ticked. Each row is one device the agent may act on,
// with the services ticked for it. Then how it acts, and the instructions it may pause or resume. The server checks all of it again.
import { element } from "./dom.js";
import { checkBox, fieldBlock } from "./agent-view.js";
import { serviceWords } from "./agent-act-text.js";

const MAX_ROWS = 10;

const ACT_TOOLS = ["call_service", "pause_instruction", "resume_instruction"];

const MODE_NAME = "act-mode";

const MODES = [
  { value: "ask_first", label: "Always ask me first" },
  { value: "act_directly", label: "Act directly where I allowed it (Settings → Devices), ask me first elsewhere" }
];

const MUTED_LINE = "Acting goes through the same checks as your instructions: protected devices are never touched, your own changes win, and dry run is respected.";

// agent is the agent being edited, or null for a new one. devices are the home's devices, actServices is the table of services by
// domain, instructions are the user's instructions, entityAreas is the room of each device by Home Assistant's areas, and scopeNow returns the scope as the form has it at that moment.
export function actEditor(agent, devices, actServices, instructions, entityAreas, scopeNow) {
  const rights = [];
  const rowsBox = element("div");
  const addButton = element("button", "button", "Add a device");
  addButton.type = "button";
  addButton.addEventListener("click", () => addRow({ entityId: "", services: [] }));

  const modes = modeChoices(agent?.actMode ?? "ask_first");
  const instructionChecks = instructionChoices(instructions, agent?.instructions ?? []);

  const content = element("div");
  content.append(
    element("p", "form-label", "Devices it may act on"),
    rowsBox,
    addButton,
    element("p", "form-label", "How it acts"),
    ...modes.map(mode => mode.label),
    element("p", "form-label", "Instructions it may pause or resume"),
    ...instructionChecks.map(item => item.check.label),
    element("p", "form-help", MUTED_LINE)
  );

  const node = fieldBlock("Act in the home", "Shown when a tool that acts is ticked. Nothing here acts until the tool does.", content);
  node.hidden = true;

  for (const right of agent?.actions ?? []) {
    addRow(right);
  }

  // Adds one row. The button is off when the agent has the most rows, so the server's limit is not hit by the form.
  function addRow(right) {
    const row = rightRow(right, offeredDevices(devices, scopeNow(), right.entityId, actServices, entityAreas), () => removeRow(row));
    rights.push(row);
    rowsBox.append(row.node);
    addButton.disabled = rights.length >= MAX_ROWS;
  }

  function removeRow(row) {
    rights.splice(rights.indexOf(row), 1);
    row.node.remove();
    addButton.disabled = rights.length >= MAX_ROWS;
  }

  return {
    node,
    showFor: toolNames => {
      node.hidden = !toolNames.some(name => ACT_TOOLS.includes(name));
    },
    read: () => ({
      actions: rights.map(row => row.read()).filter(right => right.entityId !== ""),
      actMode: modes.find(mode => mode.box.checked)?.value ?? "ask_first",
      instructions: instructionChecks.filter(item => item.check.box.checked).map(item => item.id)
    })
  };
}

// One device with its services. Choosing another device clears the services, since they belong to the device's domain.
function rightRow(right, offered, onRemove) {
  const select = element("select", "field");
  select.append(new Option("Choose a device", "", false, right.entityId === ""));
  for (const device of offered) {
    select.append(new Option(`${device.name} (${device.entityId})`, device.entityId, false, device.entityId === right.entityId));
  }

  // A device that is saved but no longer in the home stays in the row, so saving the form does not drop it without the user seeing.
  if (right.entityId !== "" && !offered.some(device => device.entityId === right.entityId)) {
    select.append(new Option(`${right.entityId} (not in Home Assistant)`, right.entityId, false, true));
  }

  const servicesBox = element("div", "act-services");
  let checks = [];

  // Draws one tick box per service the device's domain allows, with the ticks given in chosen.
  const drawServices = (entityId, chosen) => {
    const names = servicesOf(offered, entityId);
    checks = names.map(service => ({ service, check: checkBox(serviceWords(service), chosen.includes(service)) }));
    servicesBox.replaceChildren(...checks.map(item => item.check.label));
  };

  select.addEventListener("change", () => drawServices(select.value, []));
  drawServices(right.entityId, right.services);

  const remove = element("button", "button", "Remove");
  remove.type = "button";
  remove.addEventListener("click", onRemove);

  const node = element("div", "act-row");
  node.append(select, servicesBox, remove);

  return {
    node,
    read: () => ({
      entityId: select.value,
      services: checks.filter(item => item.check.box.checked).map(item => item.service)
    })
  };
}

// The services the table allows for the chosen device's domain. An empty choice, or a device that is not offered, has none.
function servicesOf(offered, entityId) {
  const device = offered.find(item => item.entityId === entityId);
  return device ? device.services : [];
}

// The devices a row may name: the devices of a domain the table lists, that are in the agent's scope. The saved device is offered
// too, even when it is out of scope now, so the row still shows what was saved.
function offeredDevices(devices, scope, savedEntityId, actServices, entityAreas) {
  return devices
    .filter(device => actServices[device.domain] !== undefined)
    .filter(device => device.entityId === savedEntityId || (device.isProtected !== true && inScope(device, scope, entityAreas)))
    .map(device => ({ ...device, services: actServices[device.domain] }));
}

// Whole home, the device by name, or a room the scope names. The room is Home Assistant's area, as the server checks it, and not
// Grubbling's own room name. A protected device is not offered, since the server refuses it.
function inScope(device, scope, entityAreas) {
  return scope.wholeHome || scope.entityIds.includes(device.entityId) || scope.areas.includes(entityAreas[device.entityId]);
}

function modeChoices(current) {
  return MODES.map(mode => {
    const box = element("input");
    box.type = "radio";
    box.name = MODE_NAME;
    box.value = mode.value;
    box.checked = mode.value === current;

    const label = element("label", "check-row");
    label.append(box, element("span", null, mode.label));
    return { value: mode.value, box, label };
  });
}

// Every instruction the user has, and the ones the agent already may pause that are no longer listed, so saving does not drop them.
function instructionChoices(instructions, chosen) {
  const ids = [...new Set([...instructions.map(item => item.id), ...chosen])];
  return ids.map(id => {
    const instruction = instructions.find(item => item.id === id);
    const caption = instruction ? instruction.text : `${id} (no longer listed)`;
    return { id, check: checkBox(caption, chosen.includes(id)) };
  });
}
