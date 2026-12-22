// A suggestion from the Today page, waiting for the Instructions tab. Its text only fills a box there. Nothing is sent
// until the user presses the button in that box, so the user always approves the change.
let waiting = null;

// Keeps the suggestion and opens the Instructions tab. A suggestion for one instruction opens that instruction's page,
// where its box is. Any other suggestion opens the list, where the New box is. The tab reads the suggestion when it shows.
export function offerSuggestion(suggestion) {
  waiting = { instructionId: suggestion.instructionId ?? null, text: suggestion.text };
  location.hash = waiting.instructionId ? `#instructions/all/${encodeURIComponent(waiting.instructionId)}` : "#instructions";
}

// The text for the change box of one instruction, or "" when no suggestion is waiting for it.
export function waitingTextFor(instructionId) {
  return waiting?.instructionId === instructionId ? waiting.text : "";
}

// The text for the new-instruction box, or "" when the waiting suggestion is for an instruction.
export function waitingNewText() {
  return waiting?.instructionId === null ? waiting.text : "";
}

// Forgets the suggestion once it was sent, so the box is not filled again.
export function clearWaiting() {
  waiting = null;
}
