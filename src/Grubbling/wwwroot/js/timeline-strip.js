// A plain strip of one day's prices, one thin bar per price, with the times a plan chose drawn over them. The bars and the
// chosen times share one time axis, so a chosen time sits right above the prices it was picked from.
import { element } from "./dom.js";
import { formatClock, hourAndMinute } from "./time.js";

const SVG_NS = "http://www.w3.org/2000/svg";
const VIEW_WIDTH = 1000;
const VIEW_HEIGHT = 40;
const HOUR_MS = 60 * 60 * 1000;
const DEFAULT_CAPTION = "Prices of the day. The chosen times are highlighted.";

// The slots are the day's prices, as readSlots() gives them (times in milliseconds). Blocks come from the event, as text.
// Null when there are no prices to draw against.
export function priceStrip(slots, blocks, caption = DEFAULT_CAPTION) {
  if (slots.length === 0) {
    return null;
  }

  const axis = {
    start: Math.min(...slots.map(slot => slot.start)),
    end: Math.max(...slots.map(slot => slot.end))
  };

  const scale = priceScale(slots);
  const svg = svgElement("svg", {
    class: "tl-strip",
    viewBox: `0 0 ${VIEW_WIDTH} ${VIEW_HEIGHT}`,
    preserveAspectRatio: "none",
    role: "img",
    "aria-label": "Prices of the day, with the chosen times highlighted"
  });

  for (const slot of slots) {
    svg.append(barNode(slot, axis, scale));
  }

  for (const block of blocks) {
    const chosen = chosenNode(block, axis);
    if (chosen) {
      svg.append(chosen);
    }
  }

  // Today's strip also shows where the day has got to.
  const now = Date.now();
  if (now > axis.start && now < axis.end) {
    const x = xOf(now, axis);
    svg.append(svgElement("line", { x1: x, x2: x, y1: 0, y2: VIEW_HEIGHT, class: "tl-strip-now" }));
  }

  const wrap = element("div", "tl-strip-wrap");
  wrap.append(svg, hourLabels(axis), element("p", "tl-strip-caption", caption));
  return wrap;
}

// Clock labels under the bars, so a highlighted stretch can be read as a time. Fewer of them on a longer axis, so they
// do not run into each other on a phone.
function hourLabels(axis) {
  const every = axis.end - axis.start > 30 * HOUR_MS ? 12 : 6;
  const row = element("div", "tl-strip-hours");
  row.setAttribute("aria-hidden", "true");

  for (let time = axis.start; time < axis.end; time += HOUR_MS) {
    const { hour, minute } = hourAndMinute(new Date(time));
    // A label near the right edge would stick out of the box.
    if (hour % every !== 0 || minute !== 0 || time > axis.end - (axis.end - axis.start) / 12) {
      continue;
    }

    const label = element("span", "", formatClock(new Date(time)));
    label.style.left = `${(xOf(time, axis) / VIEW_WIDTH) * 100}%`;
    row.append(label);
  }

  return row;
}

// Bars start from zero, and go down to the lowest price when prices are below zero, the same as the Today chart.
function priceScale(slots) {
  const prices = slots.map(slot => slot.price);
  const low = Math.min(0, ...prices);
  const high = Math.max(0, ...prices);
  return { low, high: high === low ? low + 1 : high };
}

function barNode(slot, axis, scale) {
  const left = xOf(slot.start, axis);
  const right = xOf(slot.end, axis);
  const top = yOf(Math.max(slot.price, 0), scale);
  const bottom = yOf(Math.min(slot.price, 0), scale);

  return svgElement("rect", {
    x: left + 1,
    y: top,
    width: Math.max(right - left - 2, 1),
    height: Math.max(bottom - top, 1),
    class: "tl-strip-price"
  });
}

// A chosen time that lies outside the day is left out, so no sliver is drawn where there is no price.
function chosenNode(block, axis) {
  const start = Date.parse(block.startUtc);
  const end = Date.parse(block.endUtc);
  if (end <= axis.start || start >= axis.end) {
    return null;
  }

  const left = xOf(Math.max(start, axis.start), axis);
  const right = xOf(Math.min(end, axis.end), axis);
  return svgElement("rect", {
    x: left,
    y: 0,
    width: Math.max(right - left, 2),
    height: VIEW_HEIGHT,
    class: "tl-strip-chosen"
  });
}

function xOf(timeMs, axis) {
  return ((timeMs - axis.start) / (axis.end - axis.start)) * VIEW_WIDTH;
}

function yOf(price, scale) {
  return ((scale.high - price) / (scale.high - scale.low)) * VIEW_HEIGHT;
}

function svgElement(name, attributes) {
  const node = document.createElementNS(SVG_NS, name);
  for (const [key, value] of Object.entries(attributes)) {
    node.setAttribute(key, String(value));
  }

  return node;
}
