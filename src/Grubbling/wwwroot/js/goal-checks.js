// What the goal checks say, in plain words: one line under each goal on the Today page, and the summary on the goal's card.
// The text is built with textContent only, like the rest of the page.
import { getJson } from "./api.js";
import { element } from "./dom.js";
import { dayAndClock, weekdayAndClock } from "./time.js";

const WEEK_MS = 7 * 24 * 60 * 60 * 1000;

// The part of a price unit that says the price is per kWh. A cost is only shown for such a unit.
const PER_KWH = /\/kWh/i;

// The card shows the last week, so it asks for more checks than the API's default of 30.
const CARD_LIMIT = 100;
const MISS_COUNT = 3;

// The checks of one goal, newest first.
function loadChecks(instructionId, limit) {
  return getJson(`api/checks?instructionId=${encodeURIComponent(instructionId)}&limit=${limit}`);
}

// The newest check of a goal, or null when the goal has none yet.
export async function newestCheck(instructionId) {
  const checks = await loadChecks(instructionId, 1);
  return checks[0] ?? null;
}

// The lines under a goal's card: the week's score, the latest misses and the prices of the newest check.
// Nothing at all when the goal has no check in the last week, so a new goal shows no empty-state noise.
export async function goalCheckLines(instructionId, nowMs = Date.now()) {
  const checks = await loadChecks(instructionId, CARD_LIMIT);
  const week = checks.filter(check => Date.parse(check.deadlineUtc) >= nowMs - WEEK_MS);
  if (week.length === 0) {
    return [];
  }

  const lines = [element("p", "detail-line", weekText(week))];
  for (const check of week.filter(check => !check.met).slice(0, MISS_COUNT)) {
    const text = `${dayAndClock(new Date(check.deadlineUtc))}: ${ranText(check)}`;
    lines.push(element("p", "muted", withDryRun(text, check)));
  }

  // The newest check comes first in the list.
  const prices = priceText(checks[0]);
  if (prices !== null) {
    lines.push(element("p", "muted", withDryRun(prices, checks[0])));
  }

  return lines;
}

// One line for the Today page, such as "Mon 06:30: ready ✓ · ran 2.0 h · avg 0.41".
export function newestCheckLine(check) {
  const line = element("p", "check-line");
  const mark = element("span", check.met ? "check-met" : "check-missed", check.met ? "✓" : "✗");
  line.append(`${weekdayAndClock(new Date(check.deadlineUtc))}: ${check.met ? "ready" : "not ready"} `, mark);
  line.append(` · ${ranText(check)}`);

  const average = check.met ? price(check.averagePrice) : null;
  if (average !== null) {
    line.append(` · avg ${average}`);

    const cost = costText(check);
    if (cost !== null) {
      line.append(` · ${cost}`);
    }

    line.append(sunText(check));
  }

  if (check.dryRun) {
    line.append(" (dry run)");
  }

  return line;
}

function weekText(week) {
  const met = week.filter(check => check.met).length;
  return `Last 7 days: ${met} of ${week.length} ready on time`;
}

// "ran 2.0 h" when the goal was met, "ran 1.5 of 2 h" when it was not.
function ranText(check) {
  if (check.oneRun) {
    return oneRunText(check);
  }

  const ran = check.ranHours.toFixed(1);
  return check.met ? `ran ${ran} h` : `ran ${ran} of ${check.neededHours} h`;
}

// A OneRun goal reads its longest unbroken run, and whether it was met decides the wording. Met: "ran 2.0 h in one go",
// with ", 1 more run" when the device also ran in other pieces. Not met in two or more runs: "split into 2 runs ✗".
// Otherwise: "ran 1.5 of 2 h".
function oneRunText(check) {
  const longest = check.longestRunHours.toFixed(1);
  if (check.met) {
    const more = check.runCount - 1;
    if (more <= 0) {
      return `ran ${longest} h in one go`;
    }

    return `ran ${longest} h in one go, ${more === 1 ? "1 more run" : `${more} more runs`}`;
  }

  if (check.runCount >= 2) {
    return `split into ${check.runCount} runs ✗`;
  }

  return `ran ${longest} of ${check.neededHours} h`;
}

// "avg 0.41 · cost 0.82 SEK, best 0.38 SEK/kWh", or null when the run had no known price.
// The cost names its own currency, so the unit is written after the best price only, or after the average when there is no cost.
function priceText(check) {
  const average = price(check.averagePrice);
  if (average === null) {
    return null;
  }

  const unit = check.unit ? ` ${check.unit}` : "";
  const cost = costText(check);
  let text = cost === null ? `avg ${average}` : `avg ${average} · ${cost}`;

  const best = price(check.bestAveragePrice);
  if (best !== null) {
    text += `, best ${best}${unit}`;
  } else if (cost === null) {
    text += unit;
  }

  return text + sunText(check);
}

// The prices rest on the solar forecast, so they are not the grid's. A check from before solar was counted has no mark.
function sunText(check) {
  return check.countsSun ? ", with your solar" : "";
}

// "cost 0.82 SEK", or null when there is no cost. Money is shown in the price unit's currency, so the per kWh part is dropped.
// Only a unit per kWh has a cost (the server gives none for other units).
function costText(check) {
  const cost = price(check.cost);
  if (cost === null || !PER_KWH.test(check.unit ?? "")) {
    return null;
  }

  return `cost ${cost} ${check.unit.replace(PER_KWH, "")}`;
}

function price(value) {
  return value === null ? null : value.toFixed(2);
}

function withDryRun(text, check) {
  return check.dryRun ? `${text} (dry run)` : text;
}
