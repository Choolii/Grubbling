// The Messages tab. "#messages" is the list of chats. "#messages/<agentId>" is the chat with one agent, and
// "#messages/<agentId>/profile" is that agent's profile. On a wide screen the list stays beside the chat or the profile.
import { selectChat } from "./messages-list.js";
import { pickHint, setPane, showInMain } from "./message-pane.js";
import { showThread } from "./message-thread.js";
import { showProfile } from "./agent-profile.js";

// Called by app.js with the part of the hash after "messages". sub is the agent's id and rest is "profile" or "".
export function showMessages(sub, rest) {
  if (!sub) {
    setPane("list");
    selectChat(null);
    showInMain(pickHint());
    return;
  }

  setPane("chat");
  selectChat(sub);
  if (rest === "profile") {
    showProfile(sub);
    return;
  }

  showThread(sub);
}
