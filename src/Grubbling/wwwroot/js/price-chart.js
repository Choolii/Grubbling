// Draws the electricity price: the day headings, the bars with the AI's stretches and the gridlines behind them, and the
// hour labels. Published prices are solid bars and the forecast is hatched.
import { element } from "./dom.js";
import { isOnAxis, percentOf, place } from "./chart-axis.js";
import { gridValues, heightOf, priceScale } from "./price-math.js";
import { clockAt, dayBounds, dayWord } from "./time-words.js";
import { dayKey, hourAndMinute, weekdayName } from "./time.js";

export { readSlots } from "./price-math.js";

const QUARTER_MS = 15 * 60 * 1000;

// The row above the bars. A day says what the AI expects of it, and that its prices are a forecast.
export function dayRow(axis, slots, looks, nowMs) {
  const row = element("div", "chart-days");
  for (let day = dayBounds(axis.start); day.start < axis.end; day = dayBounds(day.end)) {
    const cell = place(element("div", "chart-day"), day.start, day.end, axis);
    cell.append(element("div", "chart-day-name", headingName(day.start, nowMs)));
    cell.append(element("div", "chart-day-note", headingNote(day, slots, looks)));
    row.append(cell);
  }

  return row;
}

function headingName(timeMs, nowMs) {
  const word = dayWord(timeMs, nowMs);
  if (word === "Today" || word === "Tomorrow") {
    return word;
  }

  return `${weekdayName(new Date(timeMs))} ${Number(dayKey(new Date(timeMs)).slice(8))}`;
}

// "Cheap, unsure forecast". The kind comes from Days ahead, and "forecast" from the prices themselves.
function headingNote(day, slots, looks) {
  const look = looks.find(item => item.date === dayKey(new Date(day.start)));
  const daySlots = slots.filter(slot => slot.start >= day.start && slot.start < day.end);
  const forecast = daySlots.length > 0 && daySlots.every(slot => slot.forecast);
  const words = [];
  if (look) {
    words.push(look.kind.charAt(0).toUpperCase() + look.kind.slice(1));
  }

  if (forecast) {
    words.push(look && !look.sure ? "unsure forecast" : "forecast");
  }

  const text = words.join(", ");
  return text.charAt(0).toUpperCase() + text.slice(1);
}

// The plot: bands first, so the gridlines and bars are drawn over them.
export function plotNode({ axis, slots, periods, nowMs }) {
  const plot = element("div", "chart-plot");
  const scale = priceScale(slots);
  plot.append(...periods.filter(period => isOnAxis(period, axis)).map(period => bandNode(period, axis)));
  plot.append(...gridValues(scale).map(value => gridNode(value, scale)));
  if (scale.low < 0) {
    plot.append(gridNode(0, scale));
  }

  plot.append(...slots.map(slot => barNode(slot, axis, scale, nowMs)));
  return plot;
}

function bandNode(period, axis) {
  return place(element("div", `chart-band band-${period.kind}`), period.start, period.end, axis);
}

function gridNode(value, scale) {
  const line = element("div", "chart-grid");
  line.style.bottom = `${heightOf(value, scale)}%`;
  line.append(element("span", "chart-grid-label", String(value)));
  return line;
}

// A bar goes from the zero line up to its price, or down when the price is below zero. A price of 0 leaves a thin mark.
function barNode(slot, axis, scale, nowMs) {
  const bar = place(element("div", "chart-bar"), slot.start, slot.end, axis);
  const zero = heightOf(0, scale);
  const height = heightOf(slot.price, scale);
  bar.style.bottom = `${Math.min(zero, height)}%`;
  bar.style.height = `${Math.abs(height - zero)}%`;
  bar.dataset.start = String(slot.start);
  bar.classList.toggle("is-forecast", slot.forecast);
  bar.classList.toggle("is-past", slot.end <= nowMs);
  bar.classList.toggle("is-below", slot.price < 0);
  return bar;
}

// The hours under the bars: every third for two days, and only noon and midnight when more days share the width.
export function hourRow(axis, everyHours) {
  const row = element("div", "chart-hours");
  const first = Math.ceil(axis.start / QUARTER_MS) * QUARTER_MS;

  // Every quarter hour is checked, so the marks are right in zones that are not on a whole hour.
  for (let timeMs = first; timeMs < axis.end; timeMs += QUARTER_MS) {
    const { hour, minute } = hourAndMinute(new Date(timeMs));
    if (minute === 0 && hour % everyHours === 0) {
      const label = element("span", "chart-hour", String(hour).padStart(2, "0"));
      label.style.left = `${percentOf(timeMs, axis)}%`;
      row.append(label);
    }
  }

  return row;
}

// The line at this moment, over the bars and the lanes, with the clock on top. Null when now is outside the chart.
export function nowLine(axis, nowMs) {
  if (nowMs < axis.start || nowMs >= axis.end) {
    return null;
  }

  const line = element("div", "chart-now");
  line.style.left = `${percentOf(nowMs, axis)}%`;
  line.setAttribute("aria-hidden", "true");
  line.append(element("span", "chart-now-clock", clockAt(nowMs)));
  return line;
}
