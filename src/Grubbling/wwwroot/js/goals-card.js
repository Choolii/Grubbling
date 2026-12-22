// The Goals card: what is planned for each goal, and its newest check.
import { element, row } from "./dom.js";
import { newestCheckLine } from "./goal-checks.js";
import { swap } from "./keep-focus.js";

export async function fillGoals(body, goalsPromise) {
  const { plans, checks } = await goalsPromise;
  if (plans.length === 0) {
    swap(body, [element("p", "muted", "Nothing planned yet.")]);
    return;
  }

  swap(body, plans.map(plan => goalBlock(plan, checks.get(plan.instructionId))));
}

// The newest check goes under the plan's lines, when the goal has one.
function goalBlock(plan, check) {
  const block = element("div", "goal");
  block.append(element("h3", "goal-title", plan.summary));
  for (const line of plan.lines) {
    block.append(row(line));
  }

  if (check) {
    block.append(newestCheckLine(check));
  }

  return block;
}
