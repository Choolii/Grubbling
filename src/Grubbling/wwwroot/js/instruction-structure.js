// The structured result in plain words, for "How it was made". A rule shows its triggers, conditions and actions. A goal and
// an adjustment show their fields. Each line names its entity id when the entity has a friendly name, so the page can show
// the id in small text. Nothing here builds a page, so the text can be checked without a browser.
import { nameOf } from "./devices.js";
import { actionText, capitalise, conditionText, daysPhrase, effectText, quotaPhrase, triggerLine, triggersOf } from "./instruction-text.js";

// Which kind an instruction is: "rule", "goal" or "adjustment". A question has no kind yet, so it gives null.
export function kindOf(instruction) {
  return ["rule", "goal", "adjustment", "aiDecision"].find(kind => instruction[kind]) ?? null;
}

// The groups of the structured result. Each group has a title and its lines, and a line is { text, entityId }.
export function structureOf(instruction) {
  if (instruction.rule) {
    return ruleGroups(instruction.rule);
  }

  if (instruction.goal) {
    return [{ title: "Goal", lines: goalLines(instruction.goal) }];
  }

  if (instruction.adjustment) {
    return [{ title: "Adjustment", lines: adjustmentLines(instruction.adjustment) }];
  }

  if (instruction.aiDecision) {
    return [{ title: "AI decision", lines: aiDecisionLines(instruction.aiDecision) }];
  }

  return [];
}

function aiDecisionLines(decision) {
  return [
    entityLine(`Device: ${nameOf(decision.entityId)}`, decision.entityId),
    plainLine(`When AI is asked: ${decision.trigger === "new_prices" ? "whenever new prices arrive" : decision.trigger}`),
    plainLine(`May call: ${(decision.services ?? []).join(", ")}`),
    plainLine(`Purpose: ${decision.purpose}`)
  ];
}

function ruleGroups(rule) {
  const triggers = triggersOf(rule).map((trigger, index) => entityLine(triggerLine(trigger, index), trigger.entityId));
  const conditions = (rule.conditions ?? []).map(condition => entityLine(capitalise(conditionText(condition)), condition.entityId));
  const actions = (rule.actions ?? []).map(action => entityLine(capitalise(actionText(action)), action.entityId));

  return [
    { title: "Triggers", lines: triggers },
    { title: "Conditions", lines: conditions.length > 0 ? conditions : [plainLine("None")] },
    { title: "Actions", lines: actions }
  ];
}

function goalLines(goal) {
  return [
    entityLine(`Device: ${nameOf(goal.entityId)}`, goal.entityId),
    plainLine(`Run hours: ${goal.runHours}`),
    plainLine(`Ready by: ${(goal.readyBy ?? []).join(", ")}`),
    plainLine(`Days: ${daysPhrase(goal.days)}`),
    plainLine(`One run: ${goal.oneRun ? "yes" : "no"}`)
  ];
}

function adjustmentLines(adjustment) {
  if (adjustment.onWhenExpensive) {
    return switchLines(adjustment);
  }

  if (adjustment.quota) {
    return quotaLines(adjustment);
  }

  const guards = adjustment.guardSensorIds ?? [];
  const lines = [
    entityLine(`Device: ${nameOf(adjustment.entityId)}`, adjustment.entityId),
    plainLine(`Range: ${adjustment.minValue}–${adjustment.maxValue} °C`),
    plainLine(`Back to: ${normalText(adjustment.normalValue)}`)
  ];

  if (guards.length > 0) {
    lines.push(plainLine(`Guard sensors: ${guards.map(id => nameOf(id)).join(", ")}`));
  }

  if (guards.length > 0 && isSet(adjustment.guardBelow)) {
    lines.push(plainLine(`Guard below: ${adjustment.guardBelow} °C`));
  }

  if (guards.length > 0 && isSet(adjustment.guardAbove)) {
    lines.push(plainLine(`Guard above: ${adjustment.guardAbove} °C`));
  }

  const readyBy = adjustment.readyBy ?? [];
  if (readyBy.length > 0 && isSet(adjustment.readyAtLeast)) {
    lines.push(plainLine(`Ready by: ${readyBy.join(", ")}`));
    lines.push(plainLine(`Ready at least: ${adjustment.readyAtLeast} °C`));
  }

  if (adjustment.raise) {
    lines.push(plainLine(`Raise: ${raiseText(adjustment.raise)}`));
  }

  if (adjustment.effect) {
    lines.push(plainLine(`Effect: ${effectText(adjustment.effect)}`));
  }

  if (adjustment.intent) {
    lines.push(plainLine(`Intent: ${adjustment.intent}`));
  }

  return lines;
}

// "1 °C every 20 minutes". Going down is never slowed, so only the raise has a pace.
function raiseText(raise) {
  return `${raise.step} °C every ${raise.everyMinutes} minutes`;
}

// A switch that is on when it is expensive has no setting, so only the device and what counts as expensive are shown.
function quotaLines(adjustment) {
  const lines = [
    entityLine(`Device: ${nameOf(adjustment.entityId)}`, adjustment.entityId),
    plainLine(capitalise(quotaPhrase(adjustment.quota)))
  ];

  if (adjustment.intent) {
    lines.push(plainLine(`Intent: ${adjustment.intent}`));
  }

  return lines;
}

function switchLines(adjustment) {
  const lines = [
    entityLine(`Device: ${nameOf(adjustment.entityId)}`, adjustment.entityId),
    plainLine("On when electricity is expensive")
  ];

  if (adjustment.intent) {
    lines.push(plainLine(`Intent: ${adjustment.intent}`));
  }

  return lines;
}

function normalText(normalValue) {
  return isSet(normalValue) ? `${normalValue} °C` : "the setting it had before";
}

// The id is shown only when the entity has a friendly name. Without one, the name already is the id.
function entityLine(text, entityId) {
  const shown = Boolean(entityId) && nameOf(entityId) !== entityId;
  return { text, entityId: shown ? entityId : null };
}

function plainLine(text) {
  return { text, entityId: null };
}

function isSet(value) {
  return value !== null && value !== undefined;
}
