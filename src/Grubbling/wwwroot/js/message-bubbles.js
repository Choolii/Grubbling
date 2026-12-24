// One message. The user's own is a bubble on the right. The agent's is plain text over the whole width, with the steps it
// took above it. An agent's question has a label.
import { copyText } from "./copy-text.js";
import { element } from "./dom.js";
import { iconButton, iconNode } from "./icons.js";
import { formatWhen } from "./time.js";
import { markdownNode } from "./markdown-node.js";
import { stepsNode } from "./message-steps.js";

export function messageNode(agentId, message) {
  const row = element("div", `message message-${message.from}`);
  const bubble = element("div", "bubble");
  const steps = stepsNode(agentId, message);
  if (steps) {
    bubble.append(steps);
  }

  if (message.from === "agent" && message.isQuestion) {
    bubble.append(element("div", "message-question", "Question"));
  }

  // Only the agent writes Markdown. The user's own words are shown as they were typed.
  bubble.append(message.from === "agent" ? markdownNode(message.text) : element("div", "bubble-text", message.text));
  row.append(bubble, footNode(message));
  return row;
}

// The time and the copy button. With a mouse they show when it is over the message (see message-thread.css).
function footNode(message) {
  const foot = element("div", "message-foot");
  const copy = iconButton("copy", "Copy", "copy-button", () => copyMessage(copy, message.text));
  foot.append(element("span", "message-time", formatWhen(new Date(message.timeUtc))), copy);
  return foot;
}

async function copyMessage(copy, text) {
  try {
    await copyText(text);
    copy.replaceChildren(iconNode("check"));
    copy.title = "Copied";
  } catch (error) {
    console.error(error);
    copy.title = "Could not copy";
    copy.textContent = "Could not copy";
  }
}
