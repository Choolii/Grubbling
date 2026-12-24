// The agents' text in plain words: the schedule, the scope, the list row, the steps of a run. Pure, so the page and the
// tests read the same sentences. Nothing here touches the page, so the text is set with textContent by the caller.
import { dayAndClock, dayKey, formatClock } from "./time.js";
import { readSimpleCron } from "./cron-words.js";

const WEEK = ["mon", "tue", "wed", "thu", "fri", "sat", "sun"];
const WEEKDAYS = WEEK.slice(0, 5);
const WEEKEND = WEEK.slice(5);
const DAY_MS = 24 * 60 * 60 * 1000;

const RUN_LABELS = { done: "Done", capped: "Capped", failed: "Failed", stopped: "Stopped" };
const RUN_TINTS = { done: "success", capped: "warning", failed: "error" };

// The words the Grubbling events show, the same as the server's GrubblingEventKinds.
export const GRUBBLING_EVENT_WORDS = {
  new_prices: "New prices came",
  lowering_ended_early: "A lowering ended early",
  rule_missed: "A rule was missed",
  goal_missed: "A goal was not met in time",
  limit_hit: "A limit turned a device off",
  outage: "Many devices became unavailable",
  review_done: "The daily review is done",
  expectation_missed: "A device did not do what was expected",
  agent_done: "Another agent finished a run"
};

// "Every day 07:00 · cron */15 6-21 * * 1-5 · when Electrolux wp71 LED becomes heat". The times come first, then the cron,
// then the events, joined with a dot. No times, no cron and no events means the agent only runs when it is asked.
export function scheduleWords(schedule, events = [], nameOf = entityId => entityId, cron = null) {
  const times = schedule.map(entryWords).join(", ");
  const cronWords = cron ? cronText(cron) : "";
  const whens = events.map(event => eventWords(event, nameOf)).join(", ");
  const parts = [times, cronWords, whens].filter(part => part !== "");

  return parts.length > 0 ? parts.join(" · ") : "Only when you press Run now";
}

// The schedule words with the next run after them, such as "cron */15 6-21 * * 1-5 · next today 14:15". A paused agent,
// or one that runs only when asked, has no next run, so nothing is added.
export function scheduleLine(view, nameOf = entityId => entityId, now = new Date()) {
  const words = scheduleWords(view.agent.schedule, view.agent.events, nameOf, view.agent.cron);
  const next = nextRunWords(view.nextRunUtc, now);
  return next ? `${words} · next ${next}` : words;
}

// "today 14:15", "tomorrow 06:00", or the day and the date for anything later, in the home's zone. Null for no next run.
export function nextRunWords(nextRunUtc, now = new Date()) {
  if (!nextRunUtc) {
    return null;
  }

  const date = new Date(nextRunUtc);
  if (dayKey(date) === dayKey(now)) {
    return `today ${formatClock(date)}`;
  }

  if (dayKey(date) === dayKey(new Date(now.getTime() + DAY_MS))) {
    return `tomorrow ${formatClock(date)}`;
  }

  return dayAndClock(date);
}

// A simple cron reads like a time row. Any other keeps the expression.
function cronText(cron) {
  const simple = readSimpleCron(cron);
  if (!simple) {
    return `cron ${cron}`;
  }

  return simple.every ?? entryWords(simple);
}

function entryWords(entry) {
  return `${daysWords(entry.days)} ${entry.at}`;
}

// One event as the list and the page show it: "when Ytterdörr becomes on for 10 min", "when a lowering ended early".
export function eventWords(event, nameOf = entityId => entityId) {
  if (event.kind === "automation") {
    return `when ${event.entityId} runs`;
  }

  if (event.kind === "grubbling") {
    const words = GRUBBLING_EVENT_WORDS[event.event] ?? event.event;
    return `when ${lowerFirst(words)}`;
  }

  return `when ${nameOf(event.entityId)} ${stateChangeWords(event)}${waitWords(event)}`;
}

// "becomes heat", "goes above 5", "goes between 3 and 5", or "changes" when any change counts.
function stateChangeWords(event) {
  if (event.to) {
    return `becomes ${event.to}`;
  }

  if (event.above !== null && event.below !== null) {
    return `goes between ${event.above} and ${event.below}`;
  }

  if (event.above !== null) {
    return `goes above ${event.above}`;
  }

  if (event.below !== null) {
    return `goes below ${event.below}`;
  }

  return "changes";
}

function waitWords(event) {
  return event.forMinutes ? ` for ${event.forMinutes} min` : "";
}

function lowerFirst(text) {
  return text.charAt(0).toLowerCase() + text.slice(1);
}

// Null days means every day, the same as the server reads them. Days are kept in week order, whatever order they came in.
export function daysWords(days) {
  const chosen = WEEK.filter(day => (days ?? []).some(item => item.toLowerCase() === day));
  if (chosen.length === 0 || chosen.length === WEEK.length) {
    return "Every day";
  }

  if (sameDays(chosen, WEEKDAYS)) {
    return "Weekdays";
  }

  if (sameDays(chosen, WEEKEND)) {
    return "Weekends";
  }

  return chosen.map(capitalized).join(", ");
}

function sameDays(chosen, expected) {
  return chosen.join(",") === expected.join(",");
}

export function capitalized(word) {
  return word.charAt(0).toUpperCase() + word.slice(1);
}

// "Whole home", or the rooms and the number of devices, such as "Bastustuga, 2 entities".
export function scopeWords(scope) {
  if (scope.wholeHome) {
    return "Whole home";
  }

  const parts = [...scope.areas];
  if (scope.entityIds.length > 0) {
    parts.push(entityCount(scope.entityIds.length));
  }

  return parts.length > 0 ? parts.join(", ") : "Nothing chosen";
}

function entityCount(count) {
  return count === 1 ? "1 entity" : `${count} entities`;
}

// The model's name as the choices list it. Null means the drafting model, which is called by its role.
export function modelWords(modelId, choices) {
  if (!modelId) {
    return "Same as drafting";
  }

  const choice = choices.find(item => item.id === modelId);
  return choice ? choice.label : "A model that is no longer listed";
}

// "get_states" becomes "Get states", the name a chip shows.
export function toolLabel(name) {
  return capitalized(name.replace(/_/g, " "));
}

// The first clause of the tool's description, such as "Get the current state of entities". The name is used when the
// tool is not in the list any more.
export function stepTitle(toolName, tools) {
  const tool = tools.find(item => item.name === toolName);
  if (!tool) {
    return toolName;
  }

  return tool.description.split(/[:.]/)[0].trim();
}

// The text a notify or suggest step says, so the run page can show it plainly in the step. Null for any other tool, and for
// arguments that are not JSON (a cut text), where the step shows the arguments as they are.
export function saidWords(toolName, argumentsText) {
  const args = parseObject(argumentsText);
  if (!args) {
    return null;
  }

  if (toolName === "notify") {
    return [args.title, args.message].filter(part => typeof part === "string" && part !== "").join(": ");
  }

  if (toolName === "suggest_instruction" || toolName === "suggest_memory" || toolName === "suggest_handbook") {
    return typeof args.text === "string" ? args.text : null;
  }

  return null;
}

// The line under a suggestion's text on the Home card: "Sauna watch · Why it is suggested", with "· test run" when it
// came from a test run.
export function suggestionLine(suggestion) {
  const parts = [suggestion.agentName, suggestion.reason];
  if (suggestion.handbookName) {
    parts.splice(1, 0, `for the handbook ${suggestion.handbookName}`);
  }

  if (suggestion.testRun) {
    parts.push("test run");
  }

  return parts.join(" · ");
}

// The arguments of a step in short: the values only, with hours as "24 h". The text is JSON, but a text cut by the
// run log is not, and then its values are picked out of the text.
export function shortArguments(text) {
  const args = parseObject(text);
  if (!args) {
    return cutValues(text);
  }

  return Object.entries(args)
    .map(([name, value]) => valueWords(name, value))
    .filter(part => part !== "")
    .join(", ");
}

// The texts after each name in a cut JSON object, the last one without its end. Text of another kind is shown as it is.
function cutValues(text) {
  const values = [...text.matchAll(/"\w+":\s*"((?:[^"\\]|\\.)*)/g)].map(match => match[1].replace(/\\(.)/g, "$1"));
  return values.length === 0 ? text.trim() : values.join(", ");
}

function parseObject(text) {
  try {
    const value = JSON.parse(text);
    return value !== null && typeof value === "object" && !Array.isArray(value) ? value : null;
  } catch (error) {
    // A cut text is not JSON. That is an answer for the caller, not a failure, so nothing else is done.
    console.info("The arguments are not JSON. Showing them as text.", error);
    return null;
  }
}

function valueWords(name, value) {
  if (value === null || value === undefined) {
    return "";
  }

  if (Array.isArray(value)) {
    return value.join(", ");
  }

  if (name === "hours") {
    return `${value} h`;
  }

  if (typeof value === "object") {
    return JSON.stringify(value);
  }

  return String(value);
}

// The line under an agent's name in the list. It reads the schedule, then the newest run, and its first line of summary.
export function listLine(view, now = new Date(), nameOf = entityId => entityId) {
  const schedule = scheduleLine(view, nameOf, now);
  if (!view.lastRunUtc) {
    return `${schedule} · no run yet`;
  }

  const when = runWhen(new Date(view.lastRunUtc), now);
  if (view.lastRunStatus === "failed") {
    return `${schedule} · last run ${when} failed`;
  }

  if (!view.lastRunSummary) {
    return `${schedule} · last run ${when}`;
  }

  return `${schedule} · last run ${when}: ${view.lastRunSummary}`;
}

// "today 07:00", "yesterday 21:00", or the date and the time for anything older.
export function runWhen(date, now = new Date()) {
  const clock = formatClock(date);
  const day = dayKey(date);
  if (day === dayKey(now)) {
    return `today ${clock}`;
  }

  if (day === dayKey(new Date(now.getTime() - DAY_MS))) {
    return `yesterday ${clock}`;
  }

  return dayAndClock(date);
}

export function runStatusLabel(status) {
  return RUN_LABELS[status] ?? status;
}

export function runStatusTint(status) {
  return RUN_TINTS[status] ?? "neutral";
}

// The first line that has text. The runs list shows it under each run, the same as the agent's list does.
export function firstLine(text) {
  const line = (text ?? "").split("\n").map(item => item.trim()).find(item => item.length > 0);
  return line ?? "No summary";
}

// Why a run that did not finish cleanly needs a warning. A capped run has no problem text of its own.
export function problemWords(run) {
  if (run.problem) {
    return run.problem;
  }

  if (run.status === "capped") {
    return "The run hit a limit, so the agent was asked for its summary then.";
  }

  return "The run failed.";
}

// "1234 tokens" for the input and output of a run together, or null when the provider did not count them.
export function tokenWords(usage) {
  if (!usage) {
    return null;
  }

  return `${usage.promptTokens + usage.completionTokens} tokens`;
}
