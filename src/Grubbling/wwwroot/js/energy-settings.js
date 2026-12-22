import { putJson } from "./api.js";
import { element, problemFrom } from "./dom.js";
import { labelled, numberOrNull, textInput } from "./form-fields.js";

// The "What you pay" part of the Electricity price page. The server checks the values, and its answer is shown as text.
export function energyForm(home) {
  const saved = home.energy;
  const fields = {
    vatPercent: numberField(saved.vatPercent),
    feePerKwh: numberField(saved.feePerKwh),
    dayFeePerKwh: numberField(saved.dayFeePerKwh),
    dayFeeFrom: textInput("time", saved.dayFeeFrom),
    dayFeeTo: textInput("time", saved.dayFeeTo),
    maxPowerKw: numberField(saved.maxPowerKw),
    useSolar: checkbox(saved.useSolar),
    homeUseKw: numberField(saved.homeUseKw),
    sellPrice: numberField(saved.sellPrice)
  };

  const save = element("button", "button button-filled", "Save");
  const actions = element("div", "actions");
  actions.append(save);
  const result = element("div");

  const form = element("form");
  form.append(
    element("h3", "form-section", "What you pay"),
    labelled("VAT, percent", fields.vatPercent, "Leave at 0 when the sensor's price already includes VAT."),
    labelled("Fees per kWh", fields.feePerKwh, "Grid fee, energy tax and markup, with VAT, in the same unit as the sensor's price."),
    labelled("Extra weekday daytime fee per kWh", fields.dayFeePerKwh, "For a grid fee that is higher in the day, Monday to Friday. Leave at 0 without one."),
    labelled("Daytime from", fields.dayFeeFrom),
    labelled("Daytime to", fields.dayFeeTo),
    labelled(
      "Power limit for goals, kW",
      fields.maxPowerKw,
      "Goals are planned so their devices, and those the day plan switches on, do not draw more than this " +
        "together. It needs each device's power, under Settings → Devices. It is not a fuse guard: the rest of the home is not counted. Leave empty for no limit."
    ),
    checkRow("Count my solar panels", fields.useSolar, "Goals and the day plan use your own sun when that is " +
      "cheapest. It uses the solar forecast chosen in Home Assistant's Energy dashboard, and needs each device's power."),
    labelled("The home's own daytime use, kW", fields.homeUseKw, "What the home draws anyway. It takes its share of the sun first."),
    labelled("Price for sold electricity, per kWh", fields.sellPrice, "In the same unit as the price. Leave at 0 if you are not paid for it."),
    actions,
    result
  );

  form.addEventListener("submit", event => {
    event.preventDefault();
    saveEnergy(valuesOf(fields), save, result);
  });
  return form;
}

function numberField(value) {
  const input = textInput("number", value ?? "");
  input.step = "any";
  return input;
}

function checkbox(checked) {
  const box = element("input");
  box.type = "checkbox";
  box.checked = checked;
  return box;
}

function checkRow(caption, box, help) {
  const label = element("label", "check-row");
  label.append(box, element("span", null, caption));

  const field = element("div", "form-field");
  field.append(label, element("span", "form-help", help));
  return field;
}

// An empty number counts as 0, which is "none" for every fee.
function valuesOf(fields) {
  return {
    vatPercent: Number(fields.vatPercent.value),
    feePerKwh: Number(fields.feePerKwh.value),
    dayFeePerKwh: Number(fields.dayFeePerKwh.value),
    dayFeeFrom: fields.dayFeeFrom.value,
    dayFeeTo: fields.dayFeeTo.value,
    maxPowerKw: numberOrNull(fields.maxPowerKw.value),
    useSolar: fields.useSolar.checked,
    homeUseKw: Number(fields.homeUseKw.value),
    sellPrice: Number(fields.sellPrice.value)
  };
}

async function saveEnergy(values, button, result) {
  button.disabled = true;
  try {
    await putJson("api/home/energy", values);
    result.replaceChildren(element("p", "muted", "Saved. The goals are planned again within a minute."));
  } catch (error) {
    result.replaceChildren(problemFrom(error));
  } finally {
    button.disabled = false;
  }
}
