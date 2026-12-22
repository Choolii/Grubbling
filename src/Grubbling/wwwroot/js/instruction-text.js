// Plain sentences for what a goal, a rule or an adjustment does. They are read from the stored model, so no AI is needed to
// show them. The list, the page and "How it was made" all use these, so one thing reads the same everywhere.
import { nameOf } from "./devices.js";

export function describeGoal(goal) {
  const lines = [
    `Device: ${nameOf(goal.entityId)}`,
    `Run ${goal.runHours} h before ${(goal.readyBy ?? []).join(", ")}`
  ];

  if (goal.oneRun) {
    lines.push("Runs in one go");
  }

  lines.push(capitalise(daysPhrase(goal.days)));
  return lines;
}

// What an adjustment does, in plain words: its limits, the guard and the purpose. The day plan says what it does each day.
export function describeAdjustment(adjustment) {
  if (adjustment.onWhenExpensive) {
    return describeSwitch(adjustment);
  }

  if (adjustment.quota) {
    return describeQuota(adjustment);
  }

  if (adjustment.runs) {
    return describeRuns(adjustment);
  }

  const lines = [
    `Device: ${nameOf(adjustment.entityId)}`,
    `Between ${adjustment.minValue} and ${adjustment.maxValue} °C, ${backToPhrase(adjustment.normalValue)}`
  ];

  const guards = adjustment.guardSensorIds ?? [];
  if (guards.length > 0 && isSet(adjustment.guardBelow)) {
    lines.push(`Not while ${orList(guards.map(id => nameOf(id)))} is below ${adjustment.guardBelow} °C`);
  }

  if (guards.length > 0 && isSet(adjustment.guardAbove)) {
    lines.push(`Not raised while ${orList(guards.map(id => nameOf(id)))} is above ${adjustment.guardAbove} °C`);
  }

  const readyBy = adjustment.readyBy ?? [];
  if (readyBy.length > 0 && isSet(adjustment.readyAtLeast)) {
    lines.push(`Ready by ${readyBy.join(", ")} at ${adjustment.readyAtLeast} °C or more`);
  }

  if (adjustment.raise) {
    lines.push(`Goes up at most ${adjustment.raise.step} °C every ${adjustment.raise.everyMinutes} minutes`);
  }

  if (adjustment.effect) {
    lines.push(`Checked: ${effectText(adjustment.effect)}`);
  }

  if (adjustment.intent) {
    lines.push(adjustment.intent);
  }

  return lines;
}

// A switch has no setting: the day plan turns it on in the stretches it calls expensive.
function describeSwitch(adjustment) {
  const lines = [
    `Device: ${nameOf(adjustment.entityId)}`,
    "On while electricity is expensive, off otherwise"
  ];

  if (adjustment.intent) {
    lines.push(adjustment.intent);
  }

  return lines;
}

// A device that runs in turns is on during the day plan's runs and off between them. The guard sensors work as its
// thermostat: under the floor code starts a run, over the ceiling code ends one.
function describeRuns(adjustment) {
  const runs = adjustment.runs;
  const cheap = isSet(runs.cheapMaxMinutes) ? `, ${runs.cheapMaxMinutes} in the cheap hours` : "";
  const lines = [
    `Device: ${nameOf(adjustment.entityId)}`,
    `Runs in ${runs.onMode} for at most ${runs.maxMinutes} minutes at a time${cheap}, off in between`
  ];

  const guards = orList((adjustment.guardSensorIds ?? []).map(id => nameOf(id)));
  if (isSet(adjustment.guardBelow)) {
    lines.push(`Runs by itself when ${guards} is below ${adjustment.guardBelow} °C`);
  }

  if (isSet(adjustment.guardAbove)) {
    lines.push(`A run ends when ${guards} is above ${adjustment.guardAbove} °C`);
  }

  if (adjustment.intent) {
    lines.push(adjustment.intent);
  }

  return lines;
}

// A quota has no setting either: the day plan waits for cheap hours and makes sure the amount is reached in each period.
function describeQuota(adjustment) {
  const lines = [
    `Device: ${nameOf(adjustment.entityId)}`,
    capitalise(quotaPhrase(adjustment.quota))
  ];

  if (adjustment.intent) {
    lines.push(adjustment.intent);
  }

  return lines;
}

// What a quota needs, in plain words, such as "Needs 40 kWh every 7 days" or "Needs 6 hours every day".
export function quotaNeed(quota) {
  const period = quota.everyDays === 1 ? "every day" : `every ${quota.everyDays} days`;
  return `Needs ${quota.amount} ${quota.unit} ${period}`;
}

// The whole quota: what it needs, what counts it for kWh, and that it waits for the cheapest hours. For kWh the switch
// gives perHour kWh each hour, such as "about 7 kWh an hour" for a 7 kW charger.
export function quotaPhrase(quota) {
  const parts = [quotaNeed(quota)];

  if (quota.unit === "kWh" && isSet(quota.meterSensorId)) {
    parts.push(`counted by ${nameOf(quota.meterSensorId)}`);
    parts.push(`about ${quota.perHour} kWh an hour`);
  }

  parts.push("in the cheapest hours");
  return parts.join(", ");
}

// What a run or a raise should show, such as "Bastu AC plug over 500 within 5 minutes" or "Leaving water up 2 within 60
// minutes". Code checks it each time and logs a miss.
export function effectText(effect) {
  const sensor = nameOf(effect.sensorId);
  const limit = isSet(effect.above) ? `over ${effect.above}` : `up ${effect.rise}`;
  return `${sensor} ${limit} within ${effect.withinMinutes} minutes`;
}

// One line per part, so a rule reads as when, only if, then. Every trigger has a line of its own.
export function describeRule(rule) {
  const lines = [];
  triggersOf(rule).forEach((trigger, index) => {
    lines.push(triggerLine(trigger, index));
  });

  for (const condition of rule.conditions ?? []) {
    lines.push(`Only if ${conditionText(condition)}`);
  }

  for (const action of rule.actions ?? []) {
    lines.push(`Then ${actionText(action)}`);
  }

  return lines;
}

// The rule's triggers as one list. A rule with a list of triggers uses it, otherwise the single trigger is the list.
export function triggersOf(rule) {
  if (rule.triggers?.length) {
    return rule.triggers;
  }

  return [rule.trigger].filter(Boolean);
}

// One trigger as a line: "At 06:30 every day", or "When Heater turns heat for 45 minutes". The first trigger starts the
// line with "At" or "When". The later ones say "Or at" or "Or when".
export function triggerLine(trigger, index = 0) {
  if (trigger.type === "time") {
    return `${index === 0 ? "At" : "Or at"} ${trigger.at} ${daysPhrase(trigger.days)}`;
  }

  if (trigger.type === "sunrise" || trigger.type === "sunset") {
    return `${index === 0 ? "At" : "Or at"} ${sunText(trigger)} ${daysPhrase(trigger.days)}`;
  }

  return `${index === 0 ? "When" : "Or when"} ${triggerClause(trigger)}`;
}

// "sunset", or "30 min before sunset".
function sunText(trigger) {
  if (!trigger.offsetMinutes) {
    return trigger.type;
  }

  const side = trigger.offsetMinutes < 0 ? "before" : "after";
  return `${Math.abs(trigger.offsetMinutes)} min ${side} ${trigger.type}`;
}

// The part of a state or numeric trigger after "When", such as "Heater turns heat for 45 minutes".
function triggerClause(trigger) {
  if (trigger.type === "state") {
    const change = isSet(trigger.to) ? `turns ${trigger.to}` : "changes";
    return `${nameOf(trigger.entityId)} ${change}${forPhrase(trigger)}`;
  }

  if (trigger.type === "numeric") {
    return `${nameOf(trigger.entityId)} goes ${boundsText(trigger)}${forPhrase(trigger)}`;
  }

  return `(${trigger.type})`;
}

// A condition in plain words, such as "Heater is on" or "the time is between 22:00 and 06:00".
export function conditionText(condition) {
  if (condition.type === "state") {
    return `${nameOf(condition.entityId)} is ${condition.is}`;
  }

  if (condition.type === "numeric") {
    return `${nameOf(condition.entityId)} is ${boundsText(condition)}`;
  }

  if (condition.type === "time_between") {
    return `the time is between ${condition.after} and ${condition.before}`;
  }

  if (condition.type === "any") {
    return (condition.anyOf ?? []).map(conditionText).join(" or ");
  }

  return `(${condition.type})`;
}

// An action in plain words, with its entity and its data: "turn off Electrolux wp71", "set temperature Heat pump to 22".
// A notify action has no entity, so it reads as its service alone.
export function actionText(action) {
  const name = nameOf(action.entityId);
  const words = actionWords(action);
  const tail = dataTail(action.data);
  return name ? `${words} ${name}${tail}` : `${words}${tail}`;
}

// "switch.turn_off" reads as "turn off". Without an entity the domain stays, so "notify.mobile_app" reads "notify mobile app".
function actionWords(action) {
  if (!action.entityId) {
    return action.service.replaceAll(".", " ").replaceAll("_", " ");
  }

  return action.service.split(".").pop().replaceAll("_", " ");
}

// The data after the entity: "to 22" for a temperature, and "key value" for anything else.
function dataTail(data) {
  if (!data) {
    return "";
  }

  return Object.entries(data)
    .map(([key, value]) => (key === "temperature" ? ` to ${value}` : ` ${key.replaceAll("_", " ")} ${value}`))
    .join("");
}

// The short line for the list: the first trigger, then the actions, such as "When Bastustuga temperature goes above 20 → turn off Electrolux wp71".
export function ruleShort(rule) {
  const triggers = triggersOf(rule);
  const when = triggers.length === 0 ? "" : triggerLine(triggers[0]);
  const more = triggers.length > 1 ? ` (+${triggers.length - 1} more)` : "";
  const actions = (rule.actions ?? []).map(actionText).join(" and ");

  const start = `${when}${more}`;
  if (start === "") {
    return actions;
  }

  return actions === "" ? start : `${start} → ${actions}`;
}

// The short line for a goal, such as "Ready by 06:30, 2 h".
export function goalShort(goal) {
  const text = `Ready by ${(goal.readyBy ?? []).join(", ")}, ${goal.runHours} h`;
  return goal.oneRun ? `${text}, one run` : text;
}

// The short line for an adjustment, such as "17–21 °C, guarded by 3 thermometers".
export function adjustmentShort(adjustment) {
  if (adjustment.onWhenExpensive) {
    return "On when expensive";
  }

  if (adjustment.quota) {
    return quotaNeed(adjustment.quota);
  }

  // A device that runs in turns has no setting range.
  if (adjustment.runs) {
    return `Runs at most ${adjustment.runs.maxMinutes} minutes at a time`;
  }

  const text = `${adjustment.minValue}–${adjustment.maxValue} °C`;
  const guards = adjustment.guardSensorIds ?? [];
  if (guards.length === 0) {
    return text;
  }

  return `${text}, guarded by ${guards.length} ${guards.length === 1 ? "thermometer" : "thermometers"}`;
}

// "for 2 hours", "for 45 minutes", "for 2 hours 30 minutes". Minutes are written out, so nobody has to convert them.
function forPhrase(trigger) {
  if (!isSet(trigger.forMinutes)) {
    return "";
  }

  const hours = Math.floor(trigger.forMinutes / 60);
  const minutes = trigger.forMinutes % 60;
  const parts = [];
  if (hours > 0) {
    parts.push(`${hours} ${hours === 1 ? "hour" : "hours"}`);
  }

  if (minutes > 0) {
    parts.push(`${minutes} ${minutes === 1 ? "minute" : "minutes"}`);
  }

  return ` for ${parts.join(" ")}`;
}

// "above 25", "below 10", or both joined with "and".
function boundsText(item) {
  const parts = [];
  if (isSet(item.above)) {
    parts.push(`above ${item.above}`);
  }

  if (isSet(item.below)) {
    parts.push(`below ${item.below}`);
  }

  return parts.join(" and ");
}

const WEEKDAYS = ["mon", "tue", "wed", "thu", "fri"];
const WEEKEND = ["sat", "sun"];

// "every day", "on weekdays", "on weekends", or the days by name, such as "on Mon, Tue".
export function daysPhrase(days) {
  if (!isSet(days)) {
    return "every day";
  }

  const names = days.map(day => day.toLowerCase());
  if (sameDays(names, WEEKDAYS)) {
    return "on weekdays";
  }

  if (sameDays(names, WEEKEND)) {
    return "on weekends";
  }

  return `on ${days.map(capitalise).join(", ")}`;
}

function sameDays(names, wanted) {
  return names.length === wanted.length && wanted.every(day => names.includes(day));
}

function backToPhrase(normalValue) {
  if (!isSet(normalValue)) {
    return "back to the setting it had before";
  }

  return `back to ${normalValue} °C`;
}

// "A", "A or B", "A, B or C". The guard holds when any one of the sensors is below the limit, so "or" is the right word.
function orList(names) {
  if (names.length === 1) {
    return names[0];
  }

  return `${names.slice(0, -1).join(", ")} or ${names[names.length - 1]}`;
}

export function capitalise(text) {
  return text.charAt(0).toUpperCase() + text.slice(1);
}

function isSet(value) {
  return value !== null && value !== undefined;
}
