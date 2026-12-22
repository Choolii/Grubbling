// The next thing that will happen for an instruction, read from the day plan (adjustments) and the goal plans. A rule has
// no planned time: its line already says when it fires.
import { getJson } from "./api.js";
import { loadDayPlan } from "./day-plan.js";
import { formatClock, formatWhen, localToMs, setHomeZone } from "./time.js";

const DAY_MS = 24 * 60 * 60 * 1000;

// Plans are extra on the list, so a failed read leaves them out instead of hiding the instructions.
export async function loadPlans() {
  const [status, dayPlan, goalPlans] = await Promise.all([
    optional(getJson("api/status")),
    optional(loadDayPlan()),
    optional(getJson("api/goals/plans"))
  ]);

  // The day plan's clock times are in the home's zone.
  if (status) {
    setHomeZone(status.timeZone);
  }

  return { dayPlan, goalPlans: goalPlans ?? [] };
}

function optional(request) {
  return request.catch(error => {
    console.error(error);
    return null;
  });
}

// The planned stretches of one instruction, as { startUtc, endUtc, step }. step is only there for the day plan.
export function plannedBlocks(instruction, plans) {
  if (instruction.goal) {
    const plan = plans.goalPlans.find(item =>
      item.instructionId === instruction.id && item.previewOnly === instruction.previewOnly);
    return plan?.blocks ?? [];
  }

  if (instruction.adjustment) {
    const steps = plans.dayPlan?.steps ?? [];
    return steps.filter(step => step.instructionId === instruction.id).map(blockOf);
  }

  return [];
}

// A step that ends at or before its start runs over midnight.
function blockOf(step) {
  const start = localToMs(step.date, step.start);
  let end = localToMs(step.date, step.end);
  if (end <= start) {
    end += DAY_MS;
  }

  return { startUtc: new Date(start).toISOString(), endUtc: new Date(end).toISOString(), step };
}

// "Next: tomorrow 02:00–04:00", or "Now until 19:00 → 19.5 °C". Empty when nothing is planned.
export function nextText(instruction, plans, nowMs = Date.now()) {
  if (instruction.status !== "active") {
    return "";
  }

  const ahead = plannedBlocks(instruction, plans)
    .filter(block => Date.parse(block.endUtc) > nowMs)
    .sort((a, b) => Date.parse(a.startUtc) - Date.parse(b.startUtc));
  if (ahead.length === 0) {
    return "";
  }

  const { startUtc, endUtc, step } = ahead[0];
  const end = formatClock(new Date(endUtc));
  const when = Date.parse(startUtc) <= nowMs
    ? `Now until ${end}`
    : `Next: ${formatWhen(new Date(startUtc), new Date(nowMs))}–${end}`;
  return step ? `${when} → ${step.turnsOn ? "on" : `${step.value} °C`}` : when;
}
