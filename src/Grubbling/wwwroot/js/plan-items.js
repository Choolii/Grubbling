// Turns what is planned into one list of items: the goals' runs, the day plan's steps, and every other planned call.
// The chart, the list and the details all read these items. Pure: the caller passes in the names and the time.
import { actionName } from "./labels.js";
import { runsPerDevice } from "./run-blocks.js";
import { spanMs } from "./plan-marks.js";

const ON_OFF = /\.turn_(on|off)$/;

// actions from api/plan, steps from the day plan, goals from api/goals/plans, instructions from api/instructions.
// Soonest first. Items that have ended are kept, so the chart can show the hours that passed.
export function planItems({ actions, steps, goals, instructions, nameOf, nowMs }) {
  const byId = new Map(instructions.map(instruction => [instruction.id, instruction]));
  const items = [
    ...runItems(actions, goals, nowMs),
    ...stepItems(steps, byId),
    ...otherItems(actions)
  ];

  return items
    .map(item => ({ ...item, device: nameOf(item.entityId), source: sourceOf(item, goals, byId) }))
    .sort((a, b) => a.start - b.start);
}

// A run is a turn_on and its turn_off. Its end is null when nothing turns it off yet.
function runItems(actions, goals, nowMs) {
  return runsPerDevice(actions.filter(action => ON_OFF.test(action.service)), nowMs)
    .flatMap(({ entityId, blocks }) => blocks.map(block => runItem(entityId, block, actions, goals, nowMs)));
}

function runItem(entityId, block, actions, goals, nowMs) {
  const own = actions.filter(action => action.entityId === entityId);
  const on = own.find(action => Date.parse(action.atUtc) === block.start && action.service.endsWith(".turn_on"));
  const off = own.find(action => Date.parse(action.atUtc) === block.end && action.service.endsWith(".turn_off"));
  const call = on ?? off;
  const running = !on && block.start === nowMs;

  return {
    key: `run:${entityId}:${block.end ?? block.start}`,
    kind: "run",
    entityId,
    instructionId: call?.instructionId || null,
    start: block.start,
    end: block.end,
    running,
    direction: "use",
    label: "",
    what: "runs",
    title: "Run",
    // A run that is under way has no turn_on left, so the goal's own block says why it was chosen.
    reason: (running ? goalReason(goals, call?.instructionId, block) : null) ?? call?.reason ?? "",
    preview: Boolean(call?.previewOnly)
  };
}

function goalReason(goals, instructionId, block) {
  const goal = goals.find(item => item.instructionId === instructionId);
  const found = goal?.blocks?.find(item => Date.parse(item.startUtc) <= block.start && Date.parse(item.endUtc) >= block.end);
  return found?.reason ?? null;
}

function stepItems(steps, byId) {
  return steps.map(step => {
    const span = spanMs(step.date, step.start, step.end);
    return {
      key: `step:${step.entityId}:${step.date}:${step.start}`,
      kind: "step",
      entityId: step.entityId,
      instructionId: step.instructionId,
      start: span.start,
      end: span.end,
      reason: step.reason,
      preview: false,
      ...stepWords(step, byId.get(step.instructionId)?.adjustment)
    };
  });
}

// A step only says where the setting goes. Whether that is down or up is known when the instruction names the normal
// setting, and whether switching on saves power when it says so. Otherwise all steps look the same: no guessing.
function stepWords(step, adjustment) {
  if (step.turnsOn) {
    const direction = adjustment?.onWhenExpensive ? "hold" : "use";
    return { direction, label: "On", what: "switches on", title: "Switch on" };
  }

  // A no-break space, so the number and its unit stay on one line.
  const value = `${step.value}\u00a0°C`;
  const label = `${step.value}°`;
  const normal = adjustment?.normalValue;
  if (typeof normal === "number" && step.value < normal) {
    return { direction: "hold", label, what: `lowers to ${value}`, title: `Lower to ${value}` };
  }

  if (typeof normal === "number" && step.value > normal) {
    return { direction: "use", label, what: `raises to ${value}`, title: `Raise to ${value}` };
  }

  return { direction: "use", label, what: `set to ${value}`, title: `Set to ${value}` };
}

// Calls that do not switch something on or off, such as a temperature at one time.
function otherItems(actions) {
  return actions.filter(action => !ON_OFF.test(action.service)).map(action => {
    const temperature = action.data?.temperature;
    const title = typeof temperature === "number" ? `Set to ${temperature}\u00a0°C` : actionName(action.service);
    return {
      key: `call:${action.id}`,
      kind: "action",
      entityId: action.entityId,
      instructionId: action.instructionId || null,
      start: Date.parse(action.atUtc),
      end: null,
      point: true,
      direction: "use",
      label: typeof temperature === "number" ? `${temperature}°` : "",
      what: title.charAt(0).toLowerCase() + title.slice(1),
      title,
      reason: action.reason,
      preview: Boolean(action.previewOnly)
    };
  });
}

// Who decided it: the day plan for its steps, else the goal or instruction the call belongs to.
function sourceOf(item, goals, byId) {
  if (item.kind === "step") {
    return { type: "plan", name: "Day plan" };
  }

  const isGoal = goals.some(goal => goal.instructionId === item.instructionId);
  const instruction = byId.get(item.instructionId);
  const name = instruction?.summary || instruction?.text || "";
  return { type: isGoal ? "goal" : "instruction", name };
}

// The items that have not ended. A point is over once its time has passed.
export function isOver(item, nowMs) {
  return item.end === null ? Boolean(item.point) && item.start < nowMs : item.end <= nowMs;
}
