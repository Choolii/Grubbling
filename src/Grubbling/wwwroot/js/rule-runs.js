// What a rule's runs say, in plain words: one line under each rule's card, and the runs that went wrong under it.
// The text is built with textContent only, like the rest of the page.
import { getJson } from "./api.js";
import { element } from "./dom.js";
import { dayAndClock } from "./time.js";

const WEEK_MS = 7 * 24 * 60 * 60 * 1000;

// The card shows the last week, so it asks for more runs than the API's default of 30.
const CARD_LIMIT = 100;
const PROBLEM_COUNT = 3;

// The runs of one rule, newest first.
function loadRuns(instructionId) {
  return getJson(`api/rule-runs?instructionId=${encodeURIComponent(instructionId)}&limit=${CARD_LIMIT}`);
}

// The lines under a rule's card: the week's score, then the latest runs that were missed or did not reach their device.
// Nothing at all when the rule has no run in the last week, so a new rule shows no empty-state noise.
export async function ruleRunLines(instructionId, nowMs = Date.now()) {
  const runs = await loadRuns(instructionId);
  const week = runs.filter(run => !run.blockedBy && Date.parse(run.firedUtc) >= nowMs - WEEK_MS);
  if (week.length === 0) {
    return [];
  }

  const lines = [element("p", "detail-line", weekText(week))];
  for (const run of week.filter(isProblem).slice(0, PROBLEM_COUNT)) {
    lines.push(element("p", "muted", `${dayAndClock(new Date(run.firedUtc))}: ${problemText(run)}`));
  }

  return lines;
}

// "Last 7 days: ran 6 times, the device followed 6 of 6". Missed runs are counted apart, and dry runs are marked.
function weekText(runs) {
  const ran = runs.filter(run => !run.missed);
  const missed = runs.length - ran.length;
  const judged = ran.filter(isJudged);
  const followed = judged.filter(run => run.actions.every(action => action.followed !== false)).length;

  let text = `Last 7 days: ran ${ran.length} ${ran.length === 1 ? "time" : "times"}`;
  if (judged.length > 0) {
    text += `, the device followed ${followed} of ${judged.length}`;
  }

  if (missed > 0) {
    text += `, missed ${missed}`;
  }

  return runs.some(run => run.dryRun) ? `${text} (dry run)` : text;
}

// A run is judged when at least one of its calls has a known result. Dry runs and calls with no device are not.
function isJudged(run) {
  return run.actions.some(action => action.followed !== null);
}

function isProblem(run) {
  return run.missed || run.actions.some(action => action.followed === false);
}

// Names the first call that did not reach its device, with the state the device was in instead.
function problemText(run) {
  if (run.missed) {
    return "did not run, so the automation may be off in Home Assistant";
  }

  const action = run.actions.find(item => item.followed === false);
  return `${action.entityId} is ${action.actual}, not ${action.expected}`;
}
