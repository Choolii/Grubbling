import { getJson } from "./api.js";
import { element } from "./dom.js";

// The day plan is read once with the Instructions list (see instructions.js), not once per card. A 204 answer has no
// body, so it reads as null: no plan has been made yet.
export function loadDayPlan() {
  return getJson("api/day-plan");
}

const NO_PLAN_YET = "No day plan yet.";
const NO_CHANGE_TODAY = "No change planned today.";

// The lines under an active adjustment: its steps in the plan, what Grubbling does with it now, or the plan's outlook when
// it has no step for this one. The plan's text is shown with textContent (see dom.js), so the AI's words are never read as HTML.
export function dayPlanLines(plan, instructionId) {
  if (!plan) {
    return [element("p", "detail-line muted", NO_PLAN_YET)];
  }

  const steps = plan.steps.filter(step => step.instructionId === instructionId);
  const state = stateText(plan, instructionId);
  if (steps.length === 0 && state === null) {
    return [
      element("p", "detail-line", NO_CHANGE_TODAY),
      element("p", "detail-line muted", plan.outlook)
    ];
  }

  const lines = steps.map(step => element("p", "detail-line", stepText(step, plan.day)));
  if (state !== null) {
    lines.push(element("p", "detail-line", state));
  }

  return lines;
}

// "08:00–10:00 → 18 °C. Most expensive stretch of the day". A step on another day than the plan's says "Tomorrow".
function stepText(step, planDay) {
  const when = step.date === planDay ? "" : "Tomorrow ";
  const what = step.turnsOn ? "on" : `${step.value} °C`;
  return `${when}${step.start}–${step.end} → ${what}. ${step.reason}`;
}

// "Now: lowered to 20 °C until 20:00, then back to 21 °C." or "Skipped 17:00–20:00: ...". Null when nothing is going on.
function stateText(plan, instructionId) {
  const found = plan.adjustments.find(item => item.instructionId === instructionId);
  return found ? found.text : null;
}
