import { approveAction, loadWaitingActions, rejectAction } from "./agent-api.js";
import { button, element, problemFrom, stackedRow } from "./dom.js";
import { expiresWords, waitingTitle } from "./agent-act-text.js";
import { grubNode } from "./grub.js";

// The requests this tab answers: a disable and a clear of history. The other requests, such as a pause, are on the Home tab.
const STORAGE_SERVICES = ["grubbling.disable_entity", "grubbling.purge_history"];

// The box under "Waiting for your answer". Each answer shows what happened, and then the list is read again.
export async function requestsPanel() {
  const box = element("div", "storage-requests");
  await drawRequests(box, null);
  return box;
}

async function drawRequests(box, notice) {
  try {
    const waiting = await loadWaitingActions();
    const requests = waiting.filter(item => STORAGE_SERVICES.includes(item.service));
    box.classList.toggle("storage-asking", requests.length > 0);
    const nodes = [heading(requests.length > 0)];
    if (notice) {
      nodes.push(notice);
    }

    if (requests.length === 0) {
      nodes.push(element("p", "muted", "Nothing is waiting for your answer."));
    }

    for (const request of requests) {
      nodes.push(requestRow(request, box));
    }

    box.replaceChildren(...nodes);
  } catch (error) {
    box.replaceChildren(problemFrom(error));
  }
}

// The Storage keeper's character, which looks up with a question when something waits.
function heading(asking) {
  const node = element("div", "storage-asker");
  node.append(grubNode("storage", asking ? "ask" : "awake", 48), element("h3", "storage-heading", "Waiting for your answer"));
  return node;
}

// The title says what the agent wants to do, with the reason and the time left under it. Approve runs it, Reject only marks it.
function requestRow(request, box) {
  const actions = element("div", "suggestion-actions");
  actions.append(
    filled(button("Approve", () => decide(box, actions, () => approveAction(request.id)))),
    button("Reject", () => decide(box, actions, () => rejectAction(request.id)))
  );

  return stackedRow(waitingTitle(request), `${request.reason} · ${expiresWords(request.expiresUtc)}`, actions);
}

function filled(node) {
  node.classList.add("button-filled");
  return node;
}

// Both buttons go off at the first click, so a second click cannot send a second answer. The outcome is shown, then the list is read again.
async function decide(box, actions, send) {
  actions.querySelectorAll("button").forEach(item => { item.disabled = true; });

  try {
    const reply = await send();
    await drawRequests(box, element("p", "notice", reply.outcome || "Rejected."));
  } catch (error) {
    await drawRequests(box, problemFrom(error));
  }
}
