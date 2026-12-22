// The Timeline part of History: one day of what Grubbling decided, did and noticed, with filters and a copy-as-text button.
// It loads when the part is opened and when the day changes, so an open panel is not closed by a refresh.
import { getJson, getText } from "./api.js";
import { chip, element, problemFrom } from "./dom.js";
import { loadDeviceNames, nameOf } from "./devices.js";
import { dayKey, setHomeZone } from "./time.js";
import { readSlots } from "./price-chart.js";
import { timelineNodes } from "./timeline-events.js";

// The types a person can hide. Reviews are not in the list, because the day's review is always shown.
const TYPE_FILTERS = [
  ["decision", "Decisions"],
  ["action", "Actions"],
  ["rule", "Rules"],
  ["check", "Checks"],
  ["manual", "Manual"],
  ["price", "Price"],
  ["device", "Devices"],
  ["problem", "Problems"]
];

// The page shows the last fourteen days, as the reviews keep them.
const DAYS_BACK = 14;
const DAY_MS = 24 * 60 * 60 * 1000;

const dayTitle = new Intl.DateTimeFormat(undefined, { weekday: "short", day: "numeric", month: "short", timeZone: "UTC" });

// The day shown, the hidden types and the device chosen. The day is null until the tab is opened, which means today.
const view = {
  day: null,
  hidden: new Set(),
  device: "",
  events: [],
  prices: []
};

export function initTimeline() {
  document.getElementById("timeline-prev").addEventListener("click", () => shiftDay(-1));
  document.getElementById("timeline-next").addEventListener("click", () => shiftDay(1));
  document.getElementById("timeline-copy").addEventListener("click", copyAsText);
  document.getElementById("timeline-device").addEventListener("change", chooseDevice);
  buildTypeFilters();
}

// Opening the tab shows today, so "Open the timeline" from Today lands on the current day.
export async function showTimeline() {
  view.day = null;
  await loadDay();
}

async function loadDay() {
  const body = document.getElementById("timeline-body");
  body.replaceChildren(element("p", "muted", "Loading…"));
  try {
    const status = await getJson("api/status");
    setHomeZone(status.timeZone);
    await loadDeviceNames();

    const path = view.day ? `api/timeline?day=${view.day}` : "api/timeline";
    const [timeline, prices] = await Promise.all([getJson(path), getJson("api/prices")]);
    view.day = timeline.day;
    view.events = timeline.events;
    view.prices = pricesOfDay(prices, timeline.day);

    showHeader(timeline);
    fillDeviceChoices();
    renderList();
  } catch (error) {
    body.replaceChildren(problemFrom(error));
  }
}

// The day's prices from the same data as the Today chart. Only the slots that start on this day are kept.
function pricesOfDay(prices, day) {
  return readSlots(prices.slots).filter(slot => dayKey(new Date(slot.start)) === day);
}

function showHeader(timeline) {
  document.getElementById("timeline-day").textContent = dayHeading(timeline.day);

  const score = document.getElementById("timeline-score");
  score.replaceChildren(...(timeline.score ? [chip(timeline.score, "neutral")] : []));

  const today = dayKey(new Date());
  document.getElementById("timeline-next").disabled = timeline.day >= today;
  document.getElementById("timeline-prev").disabled = timeline.day <= addDays(today, -DAYS_BACK);
  document.getElementById("timeline-copy-status").textContent = "";
}

// "Mon 9 Nov", written in UTC, so the home's zone can never move the day.
function dayHeading(day) {
  return dayTitle.format(new Date(`${day}T00:00:00Z`));
}

// A day as text, "2026-11-09", moved by whole days. Written in UTC, so no zone can shift it.
function addDays(day, count) {
  const moved = new Date(new Date(`${day}T00:00:00Z`).getTime() + count * DAY_MS);
  return moved.toISOString().slice(0, 10);
}

function shiftDay(count) {
  // The day is only known once a load has worked, so a click before that does nothing.
  if (!view.day) {
    return;
  }

  view.day = addDays(view.day, count);
  loadDay();
}

function buildTypeFilters() {
  const row = document.getElementById("timeline-filters");
  row.replaceChildren(...TYPE_FILTERS.map(([type, label]) => typeFilter(type, label)));
}

function typeFilter(type, label) {
  const button = element("button", "timeline-chip", label);
  button.type = "button";
  button.setAttribute("aria-pressed", "true");
  button.addEventListener("click", () => {
    const shown = button.getAttribute("aria-pressed") === "true";
    button.setAttribute("aria-pressed", String(!shown));
    if (shown) {
      view.hidden.add(type);
    } else {
      view.hidden.delete(type);
    }

    renderList();
  });

  return button;
}

// The devices that have events on this day, by name. "All devices" is the default.
function fillDeviceChoices() {
  const select = document.getElementById("timeline-device");
  const ids = [...new Set(view.events.map(event => event.entityId).filter(Boolean))].sort();
  const all = element("option", null, "All devices");
  all.value = "";
  select.replaceChildren(all, ...ids.map(deviceOption));

  // A device with no events on this day is no longer in the list, so the choice is cleared.
  view.device = ids.includes(view.device) ? view.device : "";
  select.value = view.device;
}

function deviceOption(entityId) {
  const option = element("option", null, nameOf(entityId));
  option.value = entityId;
  return option;
}

function chooseDevice(event) {
  view.device = event.target.value;
  renderList();
}

function renderList() {
  const body = document.getElementById("timeline-body");
  const shown = view.events.filter(isShown);

  if (view.events.length === 0) {
    body.replaceChildren(element("p", "muted", "Nothing was recorded on this day."));
    return;
  }

  if (shown.length === 0) {
    body.replaceChildren(element("p", "muted", "Nothing matches these filters."));
    return;
  }

  const list = element("ol", "timeline-list");
  list.replaceChildren(...timelineNodes(shown, view.prices));
  body.replaceChildren(list);
}

function isShown(event) {
  if (view.hidden.has(event.type)) {
    return false;
  }

  return view.device === "" || event.entityId === view.device;
}

// The text is written to the clipboard as it is on the page, for the whole day, whatever the filters are.
async function copyAsText() {
  const status = document.getElementById("timeline-copy-status");
  status.textContent = "Copying…";
  try {
    const text = await getText(`api/timeline/text?day=${view.day}`);
    await writeClipboard(text);
    status.textContent = "Copied";
  } catch (error) {
    console.error(error);
    status.textContent = `Could not copy: ${error.message}`;
  }
}

// The clipboard API is only there on secure pages. A plain page on the local network uses the older copy command.
async function writeClipboard(text) {
  if (navigator.clipboard?.writeText) {
    await navigator.clipboard.writeText(text);
    return;
  }

  const field = element("textarea", "timeline-copy-field");
  field.value = text;
  document.body.append(field);
  field.select();
  const copied = document.execCommand("copy");
  field.remove();

  if (!copied) {
    throw new Error("The browser did not allow copying.");
  }
}
