import { element, problemFrom } from "./dom.js";
import { saveDevice } from "./devices.js";

// The form that edits one device, opened under its row. The API replaces the whole profile on a save, so the form sends
// every field, not only the ones it shows. handlers.saved runs after a save. handlers.cancel closes the form.
// A refusal, such as a 400, is shown in the form.
export function deviceForm(device, handlers) {
  const fields = buildFields(device);
  const feedback = element("div", "card-feedback");

  const saveButton = element("button", "button button-filled", "Save");
  saveButton.type = "submit";
  const cancelButton = element("button", "button", "Cancel");
  cancelButton.type = "button";
  cancelButton.addEventListener("click", handlers.cancel);

  const actions = element("div", "actions");
  actions.append(saveButton, cancelButton);

  const form = element("form", "device-form");
  form.append(...fields.nodes, feedback, actions);
  form.addEventListener("submit", event => {
    event.preventDefault();
    saveForm(device, fields, feedback, saveButton, handlers);
  });

  return form;
}

// The three answers for protection. Default is null, which lets the domain decide.
const PROTECTED_CHOICES = [
  { value: "default", label: "Default", answer: null },
  { value: "protected", label: "Protected", answer: true },
  { value: "not-protected", label: "Not protected", answer: false }
];

// Builds every control once. The returned controls are what formBody reads when the form is sent.
// Room is not in the form, because it comes from Home Assistant's areas. The room the user saved is still kept in
// fields.room and sent back unchanged, so a save never clears it.
function buildFields(device) {
  const profile = device.profile;
  const canShift = element("input");
  canShift.type = "checkbox";
  canShift.checked = profile?.canShift === true;

  const powerKw = numberInput(profile?.powerKw);
  const isProtected = protectedSelect(profile?.isProtected ?? null);
  const agentsMayAct = element("input");
  agentsMayAct.type = "checkbox";
  agentsMayAct.checked = profile?.agentsMayAct === true;
  const nicknames = textInput((profile?.nicknames ?? []).join(", "), "the car, EV charger");
  const notes = textInput(profile?.notes ?? "", "Optional");
  const energySensor = textInput(profile?.energySensorId ?? "", "sensor.heat_pump_energy");

  // A protected device cannot have the agents' right, so the box follows the protection choice as the user makes it.
  isProtected.addEventListener("change", () => syncAgentsBox(agentsMayAct, isProtected, device.isProtected === true));
  syncAgentsBox(agentsMayAct, isProtected, device.isProtected === true);

  const nodes = [
    shiftField(canShift),
    labelled("Power draw in kW", powerKw, "Typical draw while running. Used to show what a run costs."),
    labelled("Protected", isProtected, "Locks, alarms and covers are protected by default. Protected means Grubbling never switches it."),
    agentsField(agentsMayAct),
    labelled("Nicknames (comma separated)", nicknames, "Other names you use, such as the car."),
    labelled("Energy sensor", energySensor, "A sensor that counts this device's energy in kWh, such as its own meter or a smart plug. Used on the Economy tab."),
    labelled("Notes", notes)
  ];

  return { nodes, canShift, powerKw, isProtected, agentsMayAct, nicknames, energySensor, notes, room: profile?.room ?? null };
}

// The checkbox for the agents' right, with its help under it. It is shown as a field of its own, as the Can shift box is.
function agentsField(box) {
  const label = element("label", "check-row");
  label.append(box, element("span", null, "Agents may control this device without asking"));

  const field = element("div", "form-field");
  field.append(label, element("span", "form-help", "Only for agents that are allowed to act on it. Protected devices are never controlled."));
  return field;
}

// Protected, by the choice or, when the choice is Default, by the domain (locks, alarms and covers). Then the box is cleared and off.
function syncAgentsBox(box, select, deviceIsProtected) {
  const protectedNow = select.value === "protected" || (select.value === "default" && deviceIsProtected);
  if (protectedNow) {
    box.checked = false;
  }

  box.disabled = protectedNow;
}

// The checkbox has its help text under it, so it is not wrapped in a plain label.
function shiftField(box) {
  const label = element("label", "check-row");
  label.append(box, element("span", null, "Can shift in time"));

  const field = element("div", "form-field");
  field.append(label, element("span", "form-help", "The planner may move when it runs, such as a water heater or an EV charger."));
  return field;
}

// A label with its control inside, so a click on the caption reaches the control. Help text sits under the control.
function labelled(caption, control, help) {
  const label = element("label", "form-field");
  label.append(element("span", "form-label", caption), control);
  if (help) {
    label.append(element("span", "form-help", help));
  }

  return label;
}

function numberInput(value) {
  const input = element("input", "field");
  input.type = "number";
  input.step = "any";
  input.placeholder = "e.g. 2.0";
  input.value = value ?? "";
  return input;
}

function textInput(value, placeholder) {
  const input = element("input", "field");
  input.type = "text";
  input.value = value;
  input.placeholder = placeholder;
  return input;
}

function protectedSelect(answer) {
  const select = element("select", "field");
  for (const choice of PROTECTED_CHOICES) {
    select.append(new Option(choice.label, choice.value, false, choice.answer === answer));
  }

  return select;
}

async function saveForm(device, fields, feedback, saveButton, handlers) {
  feedback.replaceChildren();
  saveButton.disabled = true;
  saveButton.textContent = "Saving…";

  try {
    await saveDevice(device.entityId, formBody(device, fields));
    await handlers.saved();
  } catch (error) {
    feedback.replaceChildren(problemFrom(error));
  } finally {
    saveButton.disabled = false;
    saveButton.textContent = "Save";
  }
}

function formBody(device, fields) {
  return {
    entityId: device.entityId,
    canShift: fields.canShift.checked,
    powerKw: numberOrNull(fields.powerKw.value),
    isProtected: protectedAnswer(fields.isProtected.value),
    agentsMayAct: fields.agentsMayAct.checked,
    nicknames: splitNicknames(fields.nicknames.value),
    energySensorId: trimmedOrNull(fields.energySensor.value),
    notes: trimmedOrNull(fields.notes.value),
    room: fields.room
  };
}

function protectedAnswer(value) {
  return PROTECTED_CHOICES.find(choice => choice.value === value).answer;
}

// "the car, , EV charger" becomes two names. Blank names are left out.
function splitNicknames(text) {
  return text
    .split(",")
    .map(name => name.trim())
    .filter(name => name.length > 0);
}

// Trimmed text, or null when nothing was typed.
function trimmedOrNull(text) {
  const trimmed = text.trim();
  if (trimmed.length === 0) {
    return null;
  }

  return trimmed;
}

// An empty number is sent as null, which means "not set". The server refuses a draw of zero or less, and that shows here.
function numberOrNull(text) {
  if (text.trim() === "") {
    return null;
  }

  return Number(text);
}
