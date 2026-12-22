import { getJson } from "./api.js";
import { element, problemFrom } from "./dom.js";
import { energyForm } from "./energy-settings.js";
import { learnSensor, loadHome, setForecastZone, setOnlineLookup, useLearnedSensor } from "./prices.js";
import { weekdayAndClock } from "./time.js";

// The Electricity price page in Settings. Learn asks the AI to read the sensor. The preview shows what the server proved,
// and the recipe is saved only when the user chooses Use this. Every value is shown as text, never as HTML.

// The line under Electricity price in the Settings index: the sensor and its unit, or a plain line when none is set.
// The unit is only known once prices have been read, so the sensor alone shows until then.
export async function priceStatus() {
  const [status, prices] = await Promise.all([getJson("api/status"), getJson("api/prices")]);
  if (!status.priceSensor) {
    return "No price sensor yet";
  }

  return prices.unit ? `${status.priceSensor} · ${prices.unit}` : status.priceSensor;
}

export async function showPriceSettings() {
  const body = document.getElementById("price-settings-body");
  try {
    const [home, status] = await Promise.all([loadHome(), getJson("api/status")]);
    body.replaceChildren(...cardContent(home, status));
  } catch (error) {
    body.replaceChildren(problemFrom(error));
  }
}

function cardContent(home, status) {
  const current = currentLines(home, status);
  const picker = sensorPicker(home);
  return [...current, picker, lookupField(home), forecastField(home), energyForm(home)];
}

// The price area for the forecast of the coming days. It is saved as soon as it changes. When the save fails, the choice
// goes back to its old value and the reason is shown under it.
function forecastField(home) {
  const select = element("select", "field");
  select.append(new Option("Off", ""));
  for (const zone of home.priceForecastZones ?? []) {
    select.append(new Option(zone, zone, false, zone === home.priceForecastZone));
  }

  const help = element(
    "span",
    "form-help",
    "A forecast from SpotNord for the next five days. Only the price area is sent. " +
      "The day plan uses it as a hint about the coming days, never as exact prices."
  );
  const failure = element("div");

  const field = element("div", "form-field");
  field.append(element("span", "form-label", "Price forecast area"), select, help, failure);

  let saved = select.value;
  select.addEventListener("change", async () => {
    try {
      await setForecastZone(select.value);
      saved = select.value;
      failure.replaceChildren();
    } catch (error) {
      select.value = saved;
      failure.replaceChildren(problemFrom(error));
    }
  });
  return field;
}

// The checkbox that lets learning read the integration's documentation online. It is saved as soon as it changes. When
// the save fails, the box goes back to its old value and the reason is shown under it.
function lookupField(home) {
  const box = element("input");
  box.type = "checkbox";
  box.checked = home.allowOnlineLookup === true;

  const label = element("label", "check-row");
  label.append(box, element("span", null, "Allow Grubbling to look up the integration's documentation online when learning"));

  const help = element("span", "form-help", "Only the public page on home-assistant.io is read. Nothing about your home is sent.");
  const failure = element("div");

  const field = element("div", "form-field");
  field.append(label, help, failure);

  box.addEventListener("change", () => saveLookup(box, failure));
  return field;
}

async function saveLookup(box, failure) {
  try {
    await setOnlineLookup(box.checked);
    failure.replaceChildren();
  } catch (error) {
    box.checked = !box.checked;
    failure.replaceChildren(problemFrom(error));
  }
}

// The sensor in use and what its recipe does, or a plain line when no sensor is set yet.
function currentLines(home, status) {
  if (!home.priceSensorEntityId) {
    return [element("p", "muted", "No price sensor yet.")];
  }

  return [
    element("p", "price-current", `Sensor: ${home.priceSensorEntityId}`),
    element("p", "muted", status.priceRecipeDescription ?? "")
  ];
}

// The choice of sensor, a box for any entity id, the Learn button, and the place where the preview appears.
function sensorPicker(home) {
  const input = element("input", "field");
  input.type = "text";
  input.placeholder = "sensor.nordpool_kwh_se3";
  input.value = home.priceSensorEntityId ?? home.suggestedPriceSensorEntityId ?? "";

  const learn = element("button", "button button-filled price-learn", "Learn");
  learn.type = "button";
  const actions = element("div", "actions");
  actions.append(learn);

  const result = element("div", "price-result");
  learn.addEventListener("click", () => learnAndShow(input, learn, result));

  const form = element("form");
  form.append(
    labelled("Price sensor", candidateSelect(home, input)),
    labelled("Or type its entity id", input),
    actions,
    result
  );
  form.addEventListener("submit", event => event.preventDefault());
  return form;
}

// Sensors that look like prices, as the server found them. Picking one fills the box, so the box is the one value to learn.
function candidateSelect(home, input) {
  const select = element("select", "field");
  select.append(new Option("Choose a sensor", ""));
  for (const entityId of home.priceSensorCandidates ?? []) {
    select.append(new Option(entityId, entityId, false, entityId === input.value));
  }

  select.addEventListener("change", () => {
    if (select.value) {
      input.value = select.value;
    }
  });
  return select;
}

function labelled(caption, control) {
  const label = element("label", "form-field");
  label.append(element("span", "form-label", caption), control);
  return label;
}

async function learnAndShow(input, button, result) {
  const entityId = input.value.trim();
  result.replaceChildren();
  if (entityId.length === 0) {
    result.replaceChildren(element("p", "notice notice-error", "Choose a sensor, or type its entity id."));
    return;
  }

  button.disabled = true;
  button.textContent = "Learning…";
  try {
    const answer = await learnSensor(entityId);
    if (!answer.ok) {
      result.replaceChildren(element("p", "notice notice-error", answer.error));
      return;
    }

    result.replaceChildren(previewPanel(entityId, answer));
  } catch (error) {
    result.replaceChildren(problemFrom(error));
  } finally {
    button.disabled = false;
    button.textContent = "Learn";
  }
}

// The preview in plain words, the recipe's description, and the choice to use it or drop it.
function previewPanel(entityId, answer) {
  const panel = element("div", "price-preview");
  panel.append(
    element("p", "price-preview-text", previewSentence(answer.preview)),
    element("p", "muted", answer.preview.description)
  );

  if (answer.preview.note) {
    panel.append(element("p", "muted", answer.preview.note));
  }

  const use = element("button", "button button-filled", "Use this");
  use.type = "button";
  const cancel = element("button", "button", "Cancel");
  cancel.type = "button";

  const actions = element("div", "actions");
  actions.append(use, cancel);
  panel.append(actions);

  cancel.addEventListener("click", () => panel.remove());
  use.addEventListener("click", () => useThis(entityId, answer.recipe, panel));
  return panel;
}

// Saves the recipe. The server proves it again first. A refusal is shown in the preview, and success reloads the card.
async function useThis(entityId, recipe, panel) {
  try {
    await useLearnedSensor(entityId, recipe);
    await showPriceSettings();
  } catch (error) {
    panel.append(problemFrom(error));
  }
}

// "96 prices from Sun 00:00 to Mon 23:45, 15-minute slots, 1.39-4.79 SEK/kWh. Now: 2.39 (the sensor says 2.39, matches)."
function previewSentence(preview) {
  const unit = preview.unit ? ` ${preview.unit}` : "";
  const first = weekdayAndClock(new Date(preview.firstUtc));
  const last = weekdayAndClock(new Date(preview.lastUtc));
  const range = `${preview.min.toFixed(2)}-${preview.max.toFixed(2)}${unit}`;
  let text = `${preview.slotCount} prices from ${first} to ${last}, ${preview.slotMinutes}-minute slots, ${range}.`;

  if (preview.nowPrice !== null) {
    const check = preview.matches ? " ✓" : "";
    text += ` Now: ${preview.nowPrice.toFixed(2)} (the sensor says ${preview.sensorState}${check}).`;
  }

  return text;
}
