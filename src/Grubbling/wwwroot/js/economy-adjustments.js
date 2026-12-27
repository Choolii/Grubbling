import { element } from "./dom.js";
import { countText, kwhText, moneyText } from "./economy-format.js";
import { table } from "./economy-tables.js";

// The adjusted devices with an energy figure: their energy, what it cost, and how well the use was timed. A switch with no
// energy sensor is estimated from its power. The devices with no figure are named under the table.
export function fillAdjustments(adjustments, currency) {
  const body = document.getElementById("economy-adjustments");
  const nodes = [];
  if (adjustments.perAdjustment.length === 0) {
    nodes.push(element("p", "muted", "No adjusted device with an energy figure has a day in this period yet."));
  } else {
    nodes.push(table(HEADERS, adjustments.perAdjustment.map(row => rowCells(row, currency))));
  }

  if (adjustments.withoutSensor.length > 0) {
    nodes.push(element("p", "muted", withoutSensorText(adjustments.withoutSensor)));
  }

  body.replaceChildren(...nodes);
}

const HEADERS = ["Name", "Days", "kWh", "Cost", "At day-average price", "Timing worth"];

function rowCells(row, currency) {
  return [
    row.estimated ? `${row.name} (estimated)` : row.name,
    countText(row.days),
    kwhText(row.kwh),
    moneyText(row.cost, currency, "unknown"),
    moneyText(row.averageCost, currency, "unknown"),
    moneyText(row.moved, currency, "no figure yet")
  ];
}

function withoutSensorText(names) {
  return `Not counted: ${names.join(", ")}. Add an energy sensor under Settings → Devices, or for a switch that runs in turns, its power in kW.`;
}
