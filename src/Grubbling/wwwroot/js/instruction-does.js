// The sections of an instruction's page that say what it does: the plain words, the plan and checks, and when it runs.
import { getJson } from "./api.js";
import { dayPlanLines } from "./day-plan.js";
import { element, problemFrom } from "./dom.js";
import { goalCheckLines } from "./goal-checks.js";
import { describeAdjustment, describeGoal, describeRule } from "./instruction-text.js";
import { whenLines } from "./instruction-when.js";
import { ruleRunLines } from "./rule-runs.js";

const ACTIVE = "active";

// What the instruction does, in plain words, then what it is doing now: the day plan for an adjustment, the plan and checks
// of a goal, and the runs of a rule. The lines that come from the server fill in when they arrive.
export function whatItDoes(context, dayPlan) {
  const instruction = context.instruction;
  const described = element("ul", "does");
  described.append(...describedLines(instruction).map(line => element("li", null, line)));
  const nodes = [described];

  if (instruction.adjustment && instruction.status === ACTIVE) {
    const plan = element("div", "day-steps");
    plan.append(element("h4", "made-label", "The plan"), ...dayPlanLines(dayPlan, instruction.id));
    nodes.push(plan);
  }

  if (instruction.goal) {
    nodes.push(lazyBlock(() => goalLines(instruction)));
  }

  if (instruction.rule) {
    nodes.push(lazyBlock(() => ruleRunLines(instruction.id)));
  }

  nodes.push(lazyBlock(() => whenLines(instruction)));
  return section("What it does", nodes);
}

function describedLines(instruction) {
  if (instruction.goal) {
    return describeGoal(instruction.goal);
  }

  if (instruction.rule) {
    return describeRule(instruction.rule);
  }

  if (instruction.adjustment) {
    return describeAdjustment(instruction.adjustment);
  }

  if (instruction.aiDecision) {
    return ["AI is asked whenever new electricity prices arrive.", `It may act on ${instruction.aiDecision.entityId} when agent actions are allowed for that device.`];
  }

  return [];
}

// The plan and the checks are read together. One of them failing shows its message, and the other still fills in.
async function goalLines(instruction) {
  const [plan, checks] = await Promise.all([goalPlanLines(instruction), goalCheckLines(instruction.id)]);
  return [...plan, ...checks];
}

// The plan of the goal, as the Today page shows it. Nothing when the goal has no plan yet.
async function goalPlanLines(instruction) {
  const plans = await getJson("api/goals/plans");
  const plan = plans.find(item => item.instructionId === instruction.id && item.previewOnly === instruction.previewOnly);
  return (plan?.lines ?? []).map(line => element("p", "detail-line", line));
}

// A block whose lines are read after the page is shown, so the page does not wait for them.
export function lazyBlock(load) {
  const block = element("div");
  load()
    .then(lines => block.replaceChildren(...lines))
    .catch(error => block.replaceChildren(problemFrom(error)));

  return block;
}

export function section(title, nodes) {
  const node = element("div", "page-section");
  node.append(element("h3", "section-label", title), ...nodes);
  return node;
}
