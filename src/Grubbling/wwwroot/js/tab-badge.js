import { getJson } from "./api.js";
import { element } from "./dom.js";

// The instruction and message badges show how many drafts wait, or how many messages are unread, as a small muted count. It
// does not show a red dot, so it only asks for attention. When the list cannot be read, the tab shows no count, and the
// error goes to the console.
export async function refreshInstructionsBadge() {
  const tab = document.querySelector('[data-view="instructions"]');
  try {
    const instructions = await getJson("api/instructions");
    const waiting = instructions.filter(instruction => instruction.status === "needs_info").length;
    const count = waiting > 0 ? [element("span", "tab-count", `·${waiting}`)] : [];
    tab.replaceChildren("Instructions", ...count);
  } catch (error) {
    console.error(error);
  }
}

// The Messages tab shows the unread messages of all agents together.
export async function refreshMessagesBadge() {
  const tab = document.querySelector('[data-view="messages"]');
  try {
    const chats = await getJson("api/chats");
    const unread = chats.reduce((total, chat) => total + chat.unread, 0);
    const count = unread > 0 ? [element("span", "tab-count", `·${unread}`)] : [];
    tab.replaceChildren("Messages", ...count);
  } catch (error) {
    console.error(error);
  }
}
