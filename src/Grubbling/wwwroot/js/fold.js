// A folded part of the plan card that stays open over a refresh.
import { element } from "./dom.js";
import { planState } from "./plan-state.js";

export function fold(key, title, nodes) {
  const details = element("details", "fold");
  details.open = planState.openFolds.has(key);

  const summary = element("summary", undefined, title);
  summary.dataset.key = `fold:${key}`;
  details.append(summary, ...nodes);

  details.addEventListener("toggle", () => {
    if (details.open) {
      planState.openFolds.add(key);
    } else {
      planState.openFolds.delete(key);
    }
  });
  return details;
}
