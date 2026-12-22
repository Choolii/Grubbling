import { element } from "./dom.js";
import { countText, moneyText } from "./economy-format.js";
import { dayLabel } from "./review-rows.js";

// One column per day that had AI calls. The columns show the cost when every day's cost is known, and the calls otherwise.
// The line above the chart says the value of the day that is pointed at, tapped or focused, so no day needs a label of its own.
export function fillDays(perDay, currency) {
  const title = document.getElementById("economy-days-title");
  const body = document.getElementById("economy-days");
  if (perDay.length === 0) {
    title.textContent = "AI calls per day";
    body.replaceChildren(element("p", "muted", "No AI calls in this period yet."));
    return;
  }

  const byCost = perDay.every(item => item.usage.cost !== null);
  title.textContent = byCost ? "AI cost per day" : "AI calls per day";

  const days = perDay.map(item => dayOf(item, byCost, currency));
  const readout = element("p", "economy-readout");
  readout.setAttribute("aria-live", "polite");
  const scroll = chartOf(days, readout);
  const hint = element("p", "muted scroll-hint", "Scroll sideways for earlier days.");

  body.replaceChildren(readout, element("p", "muted economy-peak", `Highest day: ${peakText(days)}`), scroll, hint);

  // Today is at the right end, so a long period starts there.
  scroll.scrollLeft = scroll.scrollWidth;
  hint.hidden = scroll.scrollWidth <= scroll.clientWidth;
}

function dayOf(item, byCost, currency) {
  const calls = `${countText(item.usage.calls)} calls`;
  return {
    day: item.day,
    value: byCost ? item.usage.cost : item.usage.calls,
    text: byCost ? moneyText(item.usage.cost, currency, "unknown") : calls
  };
}

function peakText(days) {
  const peak = days.reduce((best, day) => (day.value > best.value ? day : best));
  return peak.text;
}

function chartOf(days, readout) {
  const largest = Math.max(...days.map(day => day.value));
  const chart = element("div", "economy-chart");
  const columns = days.map((day, index) => column(day, days[index - 1], largest));
  chart.append(...columns);

  const choose = picked => {
    columns.forEach((node, index) => {
      node.tabIndex = index === picked ? 0 : -1;
      node.classList.toggle("economy-column-chosen", index === picked);
    });
    readout.replaceChildren(element("strong", "", days[picked].text), element("span", "muted", dayLabel(days[picked].day)));
  };

  columns.forEach((node, index) => {
    for (const event of ["focus", "click", "pointerenter"]) {
      node.addEventListener(event, () => choose(index));
    }
  });
  chart.addEventListener("keydown", event => moveFocus(event, columns));
  choose(days.length - 1);

  const scroll = element("div", "economy-chart-scroll");
  scroll.append(chart);
  return scroll;
}

// The date under a column is the day of the month, with the month's name where a new month begins.
function column(day, before, largest) {
  const node = element("button", "economy-column");
  node.type = "button";
  node.setAttribute("aria-label", `${dayLabel(day.day)}: ${day.text}`);

  const track = element("span", "economy-track");
  const bar = element("span", "economy-bar");
  bar.style.height = largest === 0 ? "0%" : `${(day.value / largest) * 100}%`;
  track.append(bar);

  const newMonth = !before || before.day.slice(0, 7) !== day.day.slice(0, 7);
  const month = newMonth ? monthName(day.day) : "";
  node.append(track, element("span", "economy-date", String(Number(day.day.slice(8)))), element("span", "economy-month", month));
  return node;
}

const monthFormat = new Intl.DateTimeFormat(undefined, { month: "short", timeZone: "UTC" });

function monthName(day) {
  return monthFormat.format(new Date(`${day}T00:00:00Z`));
}

// The chart is one stop for the Tab key. The arrow keys move between its days.
function moveFocus(event, columns) {
  const at = columns.indexOf(event.target);
  const next = { ArrowLeft: at - 1, ArrowRight: at + 1, Home: 0, End: columns.length - 1 }[event.key];
  if (next === undefined || !columns[next]) {
    return;
  }

  event.preventDefault();
  columns[next].focus();
}
