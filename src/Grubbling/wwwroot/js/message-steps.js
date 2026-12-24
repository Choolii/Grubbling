// What an agent does in the chat: the live view while it works, and the folded list of steps above a reply.
import { element } from "./dom.js";
import { shortArguments } from "./agent-text.js";
import { markdownNode } from "./markdown-node.js";
import { fillStepDetails } from "./message-step-details.js";
import { stepsTitle, stepWords } from "./step-words.js";

// The live view: what the agent does right now, with everything before it folded. When the reply comes, its steps are folded
// in the same place, so nothing jumps. Drawn again on every change, and fold.open remembers whether the user opened it.
export function liveNode(name, live, fold) {
  const row = element("div", "message message-agent");
  const bubble = element("div", "bubble live-run");

  // Between two steps the agent is thinking, and the user should see that it still works.
  const last = live.items.at(-1);
  const isThinking = !last || last.done;
  const finished = isThinking ? live.items : live.items.slice(0, -1);
  bubble.append(...finishedNodes(finished, fold));
  if (isThinking) {
    bubble.append(element("div", "bubble-thinking", `${name} is thinking…`));
  } else {
    bubble.append(itemNode(last));
  }

  row.append(bubble);
  return row;
}

// A text with no step before it is not folded: the agent has only said what it is going to do.
function finishedNodes(items, fold) {
  const steps = items.filter(item => item.tool !== null);
  if (steps.length === 0) {
    return items.map(itemNode);
  }

  const details = element("details", "reply-steps");
  details.open = fold.open;
  details.addEventListener("toggle", () => {
    // A view that has been drawn again is closed by the browser's own late event, not by the user.
    if (details.isConnected) {
      fold.open = details.open;
    }
  });
  details.append(element("summary", "", stepsTitle(steps)), ...items.map(itemNode));
  return [details];
}

function itemNode(item) {
  if (item.tool === null) {
    return markdownNode(item.text);
  }

  const line = element("div", item.done ? "live-step" : "live-step live-step-now");
  line.append(...stepParts(item));
  return line;
}

function stepParts(step) {
  const parts = [element("span", "", stepWords(step.tool))];
  const args = shortArguments(step.arguments);
  if (args !== "" && args !== "{}") {
    parts.push(element("span", "live-step-args", args));
  }

  if (step.failed) {
    parts.push(element("span", "live-step-failed", "did not work"));
  }

  return parts;
}

// "Worked for 12 s · 4 steps" above a reply, which opens to show them. Each step opens too, with what was asked and answered. Null when the
// agent used no tools.
export function stepsNode(agentId, message) {
  if (message.steps.length === 0) {
    return null;
  }

  const details = element("details", "reply-steps");
  details.append(element("summary", "", stepsTitle(message.steps, message.workedSeconds)));
  details.append(...message.steps.map((step, index) => openStepNode(step, body => fillStepDetails(body, agentId, message.runId, index))));
  return details;
}

// The details are read when the step is opened for the first time.
function openStepNode(step, fill) {
  const node = element("details", "live-step");
  const summary = element("summary");
  summary.append(...stepParts(step));
  const body = element("div", "step-details");
  node.append(summary, body);
  node.addEventListener("toggle", () => {
    if (node.open && body.childElementCount === 0) {
      fill(body);
    }
  });

  return node;
}
