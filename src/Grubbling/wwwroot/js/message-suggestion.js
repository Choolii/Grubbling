// A suggestion in the chat: a bordered card on the agent's side, so it does not look like a bubble. An open one has the answers
// under it. A decided one says what the user did, and the chat reads it again after each answer.
import { button, element, problemFrom } from "./dom.js";
import { dismissSuggestion } from "./agent-api.js";
import { answerLabel, useAndHandOff } from "./agent-suggestions.js";
import { formatWhen } from "./time.js";

const KIND_LABELS = { memory: "Suggests a memory note", instruction: "Suggests an instruction", handbook: "Suggests a handbook line" };

// A used memory note is saved. A used instruction is only handed to the Instructions tab, where the user saves it.
function decidedLabel(suggestion) {
  if (suggestion.status === "dismissed") {
    return "Dismissed";
  }

  if (suggestion.kind === "instruction") {
    return "Drafted";
  }

  return suggestion.kind === "handbook" ? "Added" : "Saved";
}

// The card for one suggestion. The reload is called when the user has answered it, so the thread shows the answer.
export function suggestionNode(suggestion, reload) {
  const row = element("div", "message message-agent");
  const card = element("div", "suggestion-card");
  card.append(
    element("div", "suggestion-label", KIND_LABELS[suggestion.kind]),
    element("div", "suggestion-text", suggestion.text),
    element("div", "suggestion-reason", suggestion.reason)
  );

  if (suggestion.status === "open") {
    card.append(answersNode(suggestion, reload));
  } else {
    card.append(element("div", "suggestion-decided", decidedLabel(suggestion)));
  }

  row.append(card, element("span", "message-time", formatWhen(new Date(suggestion.createdUtc))));
  return row;
}

// The use button and the dismiss button. The same answers as the Home card give.
function answersNode(suggestion, reload) {
  const actions = element("div", "suggestion-actions");
  const use = button(answerLabel(suggestion), () => send(actions, () => useAndHandOff(suggestion), reload));
  const dismiss = button("Dismiss", () => send(actions, () => dismissSuggestion(suggestion.id), reload));
  actions.append(use, dismiss);
  return actions;
}

// Both buttons go off at the first click, so a second click cannot send a second answer. A refused answer shows its reason
// and turns the buttons on again.
async function send(actions, request, reload) {
  setDisabled(actions, true);
  try {
    await request();
  } catch (error) {
    actions.after(problemFrom(error));
    setDisabled(actions, false);
    return;
  }

  reload();
}

function setDisabled(actions, disabled) {
  actions.querySelectorAll("button").forEach(item => { item.disabled = disabled; });
}
