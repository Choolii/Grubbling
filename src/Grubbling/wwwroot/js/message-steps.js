// What an agent does in the chat: the live view while it works, and the folded list of steps under a reply.
import { element } from "./dom.js";
import { shortArguments } from "./agent-text.js";
import { markdownNode } from "./markdown-node.js";
import { fillStepDetails } from "./message-step-details.js";
import { stepsTitle, stepWords } from "./step-words.js";

// The live view: what the agent writes and each tool it uses, in order. Drawn again on every change.
export function liveNode(name, live) {
  const row = element("div", "message message-agent");
  const bubble = element("div", "bubble live-run");
  bubble.append(...live.items.map(itemNode));

  // Between two steps the agent is thinking, and the user should see that it still works.
  const last = live.items.at(-1);
  if (!last || last.done) {
    bubble.append(element("div", "bubble-thinking", `${name} is thinking…`));
  }

  row.append(bubble);
  return row;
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

// "4 steps" under a reply, which opens to show them. Each step opens too, with what was asked and answered. Null when the
// agent used no tools.
export function stepsNode(agentId, message) {
  if (message.steps.length === 0) {
    return null;
  }

  const details = element("details", "reply-steps");
  details.append(element("summary", "", stepsTitle(message.steps)));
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
