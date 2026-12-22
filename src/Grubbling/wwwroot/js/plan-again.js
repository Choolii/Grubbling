// The "Plan again now" button under the chart. It makes the day plan at once, after a change, instead of waiting for the
// next check. The Home tab draws itself again while this runs, so whether it is running and how it failed is kept here.
import { postJson } from "./api.js";
import { button, problemFrom } from "./dom.js";
import { swap } from "./keep-focus.js";

let planning = false;
let failure = null;

// onDone reads the plan again. onBusy says when the planning starts and ends.
export function showPlanAgain(slot, { onDone, onBusy }) {
  const draw = () => {
    const node = button(planning ? "Planning…" : "Plan again now", () => planAgain(draw, onDone, onBusy));
    node.disabled = planning;
    swap(slot, failure ? [node, failure] : [node]);
  };
  draw();
}

async function planAgain(draw, onDone, onBusy) {
  planning = true;
  failure = null;
  draw();
  onBusy(true);

  try {
    await postJson("api/day-plan/remake");
    await onDone();
  } catch (error) {
    failure = problemFrom(error);
  }

  planning = false;
  onBusy(false);
  draw();
}
