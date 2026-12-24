// One message as a bubble. The user's messages are on the right, the agent's on the left. An agent's question has a label.
import { element } from "./dom.js";
import { formatWhen } from "./time.js";
import { markdownNode } from "./markdown-node.js";
import { stepsNode } from "./message-steps.js";

// The mark where a new conversation starts is a line across the chat.
export function messageNode(agentId, message) {
  if (message.from === "mark") {
    return element("div", "thread-mark", `${message.text} · ${formatWhen(new Date(message.timeUtc))}`);
  }

  const row = element("div", `message message-${message.from}`);
  const bubble = element("div", "bubble");
  if (message.from === "agent" && message.isQuestion) {
    bubble.append(element("div", "message-question", "Question"));
  }

  // Only the agent writes Markdown. The user's own words are shown as they were typed.
  bubble.append(message.from === "agent" ? markdownNode(message.text) : element("div", "bubble-text", message.text));
  const steps = stepsNode(agentId, message);
  if (steps) {
    bubble.append(steps);
  }

  row.append(bubble, element("span", "message-time", formatWhen(new Date(message.timeUtc))));
  return row;
}
