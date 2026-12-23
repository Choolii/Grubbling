// What an agent does in the chat: the live view while it works, and the folded list of steps under a reply.
import { element } from "./dom.js";
import { shortArguments } from "./agent-text.js";
import { stepWords } from "./step-words.js";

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
    return element("div", "bubble-text", item.text);
  }

  return stepNode(item, item.done ? "live-step" : "live-step live-step-now");
}

function stepNode(step, className) {
  const line = element("div", className);
  line.append(element("span", "", stepWords(step.tool)));

  const args = shortArguments(step.arguments);
  if (args !== "" && args !== "{}") {
    line.append(element("span", "live-step-args", args));
  }

  return line;
}

// "4 steps" under a reply, which opens to show them. Null when the agent used no tools.
export function stepsNode(steps) {
  if (!steps || steps.length === 0) {
    return null;
  }

  const details = element("details", "reply-steps");
  details.append(element("summary", "", steps.length === 1 ? "1 step" : `${steps.length} steps`));
  details.append(...steps.map(step => stepNode(step, "live-step")));
  return details;
}
