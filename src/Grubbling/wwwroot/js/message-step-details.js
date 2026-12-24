// What one step under a reply asked for and what it got back. The run log has it, so the chat itself stays small.
import { element, problemFrom } from "./dom.js";
import { loadRun } from "./agent-api.js";

const GONE = "The details of this step are no longer kept.";

export async function fillStepDetails(body, agentId, runId, index) {
  body.replaceChildren(element("div", "muted", "Reading…"));
  try {
    const run = await loadRun(agentId, runId);
    const step = run.steps[index];
    body.replaceChildren(
      element("div", "step-label", "Asked for"),
      element("pre", "", readable(step.arguments)),
      element("div", "step-label", "Got back"),
      element("pre", "", readable(step.answer))
    );
  } catch (error) {
    // Only the newest runs are kept, so an old reply has steps without a run.
    body.replaceChildren(error.status === 404 ? element("div", "muted", GONE) : problemFrom(error));
  }
}

// JSON on several lines. A long text was cut by the run log, so it is not JSON any more and is shown as it is.
export function readable(text) {
  try {
    return JSON.stringify(JSON.parse(text), null, 2);
  } catch (error) {
    console.info("The step's text is not JSON. Showing it as it is.", error);
    return text;
  }
}
