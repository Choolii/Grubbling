// One message as a bubble. The user's messages are on the right, the agent's on the left. An agent's question has a label.
import { element } from "./dom.js";
import { formatWhen } from "./time.js";
import { stepsNode } from "./message-steps.js";

export function messageNode(message) {
  const row = element("div", `message message-${message.from}`);
  const bubble = element("div", "bubble");
  if (message.from === "agent" && message.isQuestion) {
    bubble.append(element("div", "message-question", "Question"));
  }

  bubble.append(element("div", "bubble-text", message.text));
  const steps = stepsNode(message.steps);
  if (steps) {
    bubble.append(steps);
  }

  row.append(bubble, element("span", "message-time", formatWhen(new Date(message.timeUtc))));
  return row;
}
