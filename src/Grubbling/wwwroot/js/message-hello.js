// An empty chat: a greeting, and for Grubbling itself some questions to start with.
import { button, element } from "./dom.js";
import { avatarNode } from "./message-avatar.js";

const EXAMPLES = [
  "What happened at home last night?",
  "What is the plan for today, and why?",
  "Does anything need my attention?",
  "What did the electricity cost this week?"
];

// Send takes the text of the pressed question, and answers true when it was sent.
export function helloNode(chat, send) {
  const node = element("div", "hello");
  node.append(avatarNode(chat.name, "awake", 64));
  if (!chat.main) {
    node.append(element("p", "muted", "No messages yet. Say hello."));
    return node;
  }

  node.append(
    element("div", "hello-title", "What do you want to know about the home?"),
    element("p", "muted", "I can also change things, such as pausing an instruction, when you approve it."),
    examplesNode(send)
  );
  return node;
}

// The buttons go off while the question is sent, and on again if it could not be sent.
function examplesNode(send) {
  const list = element("div", "hello-examples");
  const setDisabled = disabled => list.querySelectorAll("button").forEach(item => { item.disabled = disabled; });
  list.append(...EXAMPLES.map(example => button(example, async () => {
    setDisabled(true);
    const sent = await send(example);
    if (!sent) {
      setDisabled(false);
    }
  })));
  return list;
}
