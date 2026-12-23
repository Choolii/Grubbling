// A change Grubbling asks for in the chat: a card that says what will happen, with Approve and Reject. Nothing is done
// until the user approves. An answered card says what became of it.
import { button, element, problemFrom } from "./dom.js";
import { approveAction, rejectAction } from "./agent-api.js";
import { formatWhen } from "./time.js";

// The card for one change. The reload is called when the user has answered it, so the chat shows the outcome.
export function changeNode(change, reload) {
  const row = element("div", "message message-agent");
  const card = element("div", "suggestion-card");
  card.append(
    element("div", "suggestion-label", change.status === "pending" ? "Asks for your approval" : "Asked for your approval"),
    element("strong", "", change.title),
    element("div", "suggestion-text", change.details)
  );

  if (change.status === "pending") {
    card.append(answersNode(change, reload));
  } else {
    card.append(element("div", "suggestion-decided", changeWords(change)));
  }

  row.append(card, element("span", "message-time", formatWhen(new Date(change.createdUtc))));
  return row;
}

// What became of an answered change. An approved one without an outcome is still running.
export function changeWords(change) {
  if (change.status === "approved") {
    return change.outcome ?? "Approved. Working on it…";
  }

  return change.status === "rejected" ? "Rejected. Nothing was done." : "Not answered in time. Nothing was done.";
}

export function isRunning(change) {
  return change.status === "approved" && !change.outcome;
}

function answersNode(change, reload) {
  const actions = element("div", "suggestion-actions");
  const approve = button("Approve", () => send(actions, "Working on it…", () => approveAction(change.id), reload));
  approve.classList.add("button-filled");
  const reject = button("Reject", () => send(actions, "", () => rejectAction(change.id), reload));
  actions.append(approve, reject);
  return actions;
}

// Both buttons go off at the first click, so a second click cannot send a second answer. Drafting an instruction can take
// a minute, so the card says that it is working.
async function send(actions, busyWords, request, reload) {
  actions.querySelectorAll("button").forEach(item => { item.disabled = true; });
  const note = element("div", "suggestion-decided", busyWords);
  actions.after(note);
  try {
    await request();
  } catch (error) {
    note.replaceWith(problemFrom(error));
    actions.querySelectorAll("button").forEach(item => { item.disabled = false; });
  }

  // Read again after a failure too: the answer may have been lost on the way while the change was made, or the card may have
  // been answered on another device. The card is drawn again only when it has changed.
  reload();
}
