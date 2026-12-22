// The picture of an agent in the chats and on its profile: its grubbling.
import { element } from "./dom.js";
import { grubNode, kindOf } from "./grub.js";

export function avatarNode(name, mood = "awake", size = 40) {
  const node = element("span", "avatar");
  node.setAttribute("aria-hidden", "true");

  const grub = grubNode(kindOf({ name }), mood, size);
  if (mood === "think") {
    grub.classList.add("grub-busy");
  }

  node.append(grub);
  return node;
}

// What the agent is up to, read from the newest message: working, waiting for an answer, paused, or just there.
export function moodOf({ busy, status, lastMessage }) {
  if (busy) {
    return "think";
  }

  if (status === "paused") {
    return "sleep";
  }

  return lastMessage && lastMessage.from === "agent" && lastMessage.isQuestion ? "ask" : "awake";
}
