// The plan card on the Home tab: the price now, the range, the chart with a lane per device, the list of what is decided
// and the details of the selected item. Its data is read by home-data.js. A press or a refresh draws it again from that.
import { button, element, problemFrom } from "./dom.js";
import { fitBlockLabels, laneNodes } from "./chart-lanes.js";
import { followPointer, readoutText } from "./chart-readout.js";
import { legendNode } from "./chart-legend.js";
import { swap } from "./keep-focus.js";
import { detailNodes } from "./plan-detail.js";
import { isOver } from "./plan-items.js";
import { decidedNodes } from "./plan-list.js";
import { planState } from "./plan-state.js";
import { dayRow, hourRow, nowLine, plotNode } from "./price-chart.js";
import { dayBounds } from "./time-words.js";

const RANGES = [{ key: "near", label: "Today and tomorrow" }, { key: "all", label: "All days" }];
const NEAR_MIN_WIDTH = 720;
const DAY_MIN_WIDTH = 210;

// What is drawn now. A press redraws from it, and a new refresh replaces it.
let data = null;

export function drawPlan(planData) {
  data = planData;
  keepSelection();
  drawRanges();
  drawChart();
  drawDecided();
}

// The first thing still to come is selected until the user picks another. A picked item that is gone is forgotten.
function keepSelection() {
  if (data.items.some(item => item.key === planState.selectedKey)) {
    return;
  }

  const next = data.items.find(item => !isOver(item, data.nowMs));
  planState.selectedKey = next?.key ?? null;
}

function hasForecast() {
  return data.slots.some(slot => slot.forecast);
}

function drawRanges() {
  const group = document.getElementById("plan-range");
  group.hidden = !hasForecast();
  if (!hasForecast()) {
    planState.range = "near";
  }

  swap(group, RANGES.map(rangeButton));
}

function rangeButton({ key, label }) {
  const node = button(label, () => {
    planState.range = key;
    planState.scrollLeft = null;
    drawRanges();
    drawChart();
  });
  node.classList.add("range-button");
  node.setAttribute("aria-pressed", String(planState.range === key));
  return node;
}

// Today and tomorrow end at the midnight that closes tomorrow. All days go on as far as there are prices.
function axisOf() {
  const start = data.slots[0].start;
  const end = data.slots.at(-1).end;
  if (planState.range === "all") {
    return { start, end };
  }

  const tomorrowEnd = dayBounds(dayBounds(data.nowMs).end).end;
  return { start, end: Math.min(end, tomorrowEnd) };
}

function drawChart() {
  const body = document.getElementById("price-body");
  const readout = document.getElementById("plan-readout");
  if (data.priceError || data.slots.length === 0) {
    readout.textContent = "";
    swap(body, [data.priceError ? problemFrom(data.priceError) : element("p", "muted", data.noPrices)]);
    return;
  }

  readout.textContent = readoutText(data.slots, data.unit, data.nowMs, null);

  // The chart is drawn again, so where it was scrolled to is read first. Null means start at now again.
  const shown = body.querySelector(".chart-scroll");
  if (shown && shown.clientWidth > 0 && planState.scrollLeft !== null) {
    planState.scrollLeft = shown.scrollLeft;
  }

  const axis = axisOf();
  const scroll = element("div", "chart-scroll");
  const chart = chartNode(axis);
  scroll.append(chart);
  swap(body, [scroll, legendNode(chart)]);
  settle(body, axis);
}

function chartNode(axis) {
  const slots = data.slots.filter(slot => slot.start >= axis.start && slot.start < axis.end);
  const chart = element("div", "price-chart");
  const days = Math.round((axis.end - axis.start) / (24 * 60 * 60 * 1000));
  chart.style.minWidth = `${Math.max(NEAR_MIN_WIDTH, planState.range === "all" ? days * DAY_MIN_WIDTH : 0)}px`;

  const plot = plotNode({ axis, slots, periods: data.periods, nowMs: data.nowMs });
  followPointer(plot, axis, slots, showPrice);

  chart.append(
    dayRow(axis, slots, data.looks, data.nowMs),
    plot,
    hourRow(axis, planState.range === "all" ? 12 : 3),
    ...laneNodes(data.items, axis, { selectedKey: planState.selectedKey, nowMs: data.nowMs, onPick: pick })
  );

  const line = nowLine(axis, data.nowMs);
  if (line) {
    chart.append(line);
  }

  return chart;
}

// What needs the chart on the page: the selected hours, the labels that fit, and the scroll position.
function settle(body, axis) {
  markBars(body, null);
  fitBlockLabels(body);

  const scroll = body.querySelector(".chart-scroll");
  if (!scroll || scroll.clientWidth === 0) {
    return;
  }

  if (planState.scrollLeft === null) {
    // Now a little in from the left, so what comes next is in sight.
    const nowAt = ((data.nowMs - axis.start) / (axis.end - axis.start)) * scroll.scrollWidth;
    scroll.scrollLeft = Math.max(0, nowAt - scroll.clientWidth * 0.2);
    planState.scrollLeft = scroll.scrollLeft;
  } else {
    scroll.scrollLeft = planState.scrollLeft;
  }

  scroll.onscroll = () => {
    planState.scrollLeft = scroll.scrollLeft;
  };
}

function showPrice(cursorMs) {
  document.getElementById("plan-readout").textContent = readoutText(data.slots, data.unit, data.nowMs, cursorMs);
  markBars(document.getElementById("price-body"), cursorMs);
}

// The bars of the selected item's hours, and the one under the pointer.
function markBars(body, cursorMs) {
  const item = data.items.find(entry => entry.key === planState.selectedKey);
  for (const bar of body.querySelectorAll(".chart-bar")) {
    const start = Number(bar.dataset.start);
    const picked = Boolean(item && item.end !== null && start >= item.start && start < item.end);
    bar.classList.toggle("is-picked", picked || start === cursorMs);
  }
}

function drawDecided() {
  const list = document.getElementById("decided-list");
  if (data.actionsError) {
    swap(list, [problemFrom(data.actionsError)]);
  } else {
    swap(list, decidedNodes(data.items, {
      dayPlan: data.dayPlan,
      selectedKey: planState.selectedKey,
      nowMs: data.nowMs,
      nameOf: data.nameOf,
      onPick: pick
    }));
  }

  const detail = document.getElementById("decided-detail");
  const item = data.items.find(entry => entry.key === planState.selectedKey);
  detail.hidden = !item;
  swap(document.getElementById("decided-detail-body"), detailNodes(item, data));
}

// A press on a block or a row. From the list on a phone, the details are above, so they are scrolled into sight.
function pick(key, { fromList = false } = {}) {
  planState.selectedKey = key;
  drawChart();
  drawDecided();

  if (fromList && window.matchMedia("(max-width: 800px)").matches) {
    document.getElementById("decided-detail").scrollIntoView({ block: "nearest" });
  }
}

// The labels are measured again when the screen changes.
window.addEventListener("resize", () => fitBlockLabels(document.getElementById("price-body")));
