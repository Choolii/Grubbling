// The Home card "From your agents": what the agents asked the user to approve, then the suggestions they made that the user has
// not answered yet. It is hidden when there are none. An approval runs the action, a note is saved with one click, an instruction
// is handed to the Instructions tab, and anything can be dismissed or rejected.
import { button, element, problemFrom } from "./dom.js";
import { offerSuggestion } from "./draft-handoff.js";
import { approveAction, dismissSuggestion, loadSuggestions, loadWaitingActions, rejectAction, useSuggestion } from "./agent-api.js";
import { expiresWords, waitingTitle } from "./agent-act-text.js";
import { grubNode, kindOf } from "./grub.js";
import { swap } from "./keep-focus.js";

// How long the outcome of an answer stays on the card before the card reloads.
const OUTCOME_SHOWN_MS = 4000;

// Called each time the Home tab refreshes, like the inventory card. A failed read hides the card, and the reason goes to the console.
export async function showSuggestionsCard() {
  const card = document.getElementById("suggestions-card");
  try {
    const [waiting, suggestions] = await Promise.all([loadWaitingActions(), loadSuggestions()]);
    card.hidden = waiting.length + suggestions.length === 0;
    showJump(card, waiting.length + suggestions.length);
    const disableRequests = waiting.filter(action => action.service === "grubbling.disable_entity");
    const otherRequests = waiting.filter(action => action.service !== "grubbling.disable_entity");
    const disableList = disableRequests.length ? [disableRequestList(disableRequests)] : [];
    swap(document.getElementById("suggestions-body"), [...disableList, ...otherRequests.map(actionItem), ...suggestions.map(suggestionItem)]);
  } catch (error) {
    console.error(error);
    card.hidden = true;
    showJump(card, 0);
  }
}

// The card sits under the plan, where it is easy to miss. A button at the top says how many wait, and goes to it.
function showJump(card, count) {
  const jump = document.getElementById("suggestions-jump");
  jump.hidden = count === 0;
  jump.textContent = count === 1 ? "1 thing from your agents waits for you ↓" : `${count} things from your agents wait for you ↓`;
  jump.onclick = () => card.scrollIntoView({ behavior: "smooth", block: "start" });
}

function disableRequestList(requests) {
  const section = element("div", "disable-requests");
  section.append(itemHead("storage", "Suggested entities to disable", "Waiting for your answer"));
  const choices = requests.map(action => {
    const label = element("label", "");
    const checkbox = document.createElement("input");
    checkbox.type = "checkbox";
    checkbox.dataset.key = action.id;
    label.append(checkbox, document.createTextNode(` ${waitingTitle(action)} — ${action.reason} · ${expiresWords(action.expiresUtc)}`));
    const line = element("p", "");
    line.append(label);
    section.append(line);
    return { action, checkbox, line };
  });
  const submit = button("Approve selected", async () => {
    submit.disabled = true;
    for (const choice of choices.filter(item => item.checkbox.checked && !item.checkbox.disabled)) {
      choice.checkbox.disabled = true;
      try {
        const reply = await approveAction(choice.action.id);
        choice.line.append(element("p", "notice", reply.outcome || reply.text || "Answered."));
      } catch (error) {
        choice.line.append(problemFrom(error));
        choice.checkbox.disabled = false;
      }
    }
    submit.disabled = false;
  });
  submit.classList.add("button-filled");
  section.append(submit);
  return section;
}

// Every item starts with the agent's character and name, so it is clear who asks.
function itemHead(kind, name, said) {
  const head = element("div", "from-head");
  const words = element("div");
  words.append(element("strong", undefined, name), element("div", "muted", said));
  head.append(grubNode(kind, "ask", 40), words);
  return head;
}

function fromItem(agentName, said, title, reason, actions) {
  const item = element("div", "from-item");
  item.append(itemHead(kindOf({ name: agentName }), agentName, said), element("p", "from-title", title));
  if (reason) {
    item.append(element("p", "muted", reason));
  }

  item.append(actions);
  return item;
}

// What the agent wants to do, why and how long the request waits, and then the two answers.
function actionItem(action) {
  const approve = button("Approve", () => decide(actions, () => approveAction(action.id)));
  approve.classList.add("button-filled");
  const reject = button("Reject", () => decide(actions, () => rejectAction(action.id)));
  approve.dataset.key = `approve:${action.id}`;
  reject.dataset.key = `reject:${action.id}`;

  const actions = element("div", "suggestion-actions");
  actions.append(approve, reject);
  return fromItem(action.agentName, `Asks you first · ${expiresWords(action.expiresUtc)}`, action.what, action.reason, actions);
}

// An answer to a request shows what happened for a few seconds, and then the card reloads. A refused answer shows its reason instead.
async function decide(actions, send) {
  // Both buttons go off at the first click, so a second click cannot send a second answer.
  actions.querySelectorAll("button").forEach(item => { item.disabled = true; });

  try {
    const reply = await send();
    document.getElementById("suggestions-body").replaceChildren(element("p", "notice", reply.outcome || "Rejected."));
    setTimeout(showSuggestionsCard, OUTCOME_SHOWN_MS);
  } catch (error) {
    document.getElementById("suggestions-body").replaceChildren(problemFrom(error));
  }
}

// The text is the suggestion, with the reason under it. Each one has its answer, and a dismiss.
function suggestionItem(suggestion) {
  const use = answerButton(suggestion);
  use.classList.add("button-filled");
  const dismiss = dismissButton(suggestion);
  use.dataset.key = `use:${suggestion.id}`;
  dismiss.dataset.key = `dismiss:${suggestion.id}`;

  const actions = element("div", "suggestion-actions");
  actions.append(use, dismiss);
  const said = [
    "Suggests",
    suggestion.handbookName ? `for the handbook ${suggestion.handbookName}` : null,
    suggestion.testRun ? "test run" : null
  ].filter(Boolean).join(" · ");
  return fromItem(suggestion.agentName, said, suggestion.text, suggestion.reason, actions);
}

// The label of the button that uses a suggestion. An instruction is drafted, and a note is saved.
export function answerLabel(suggestion) {
  if (suggestion.kind === "instruction") {
    return "Draft this";
  }

  return suggestion.kind === "handbook" ? "Add to handbook" : "Save note";
}

// Uses a suggestion: the server saves a note into the home's memory, and an instruction is handed to the Instructions tab,
// where the user saves it. The Home card and the chat both answer this way.
export async function useAndHandOff(suggestion) {
  await useSuggestion(suggestion.id);
  if (suggestion.kind === "instruction") {
    offerSuggestion(suggestion);
  }
}

function answerButton(suggestion) {
  return button(answerLabel(suggestion), () => answer(() => useAndHandOff(suggestion)));
}

function dismissButton(suggestion) {
  return button("Dismiss", () => answer(() => dismissSuggestion(suggestion.id)));
}

// Sends the answer, and the card reloads. A refused answer shows its reason in the card.
async function answer(send) {
  try {
    await send();
    await showSuggestionsCard();
  } catch (error) {
    document.getElementById("suggestions-body").replaceChildren(problemFrom(error));
  }
}
