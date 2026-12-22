// The two boxes an instruction page can show above its actions: the answer to the AI's questions, and a suggested change
// from the Today page (see draft-handoff.js). Each sends one request when its button is pressed, and never before.
import { postJson } from "./api.js";
import { element } from "./dom.js";
import { clearWaiting, waitingTextFor } from "./draft-handoff.js";
import { grubNode } from "./grub.js";
import { actionButton, pathOf, runAction } from "./instruction-actions.js";

// The questions, and one answer box for all of them. A text box across the whole page, because one answer often covers
// several questions. The AI reads the answer together with the conversation so far.
export function answerSection(context) {
  const section = element("div");
  const list = element("ul", "question-list");
  for (const question of context.instruction.questions) {
    list.append(element("li", "question", question));
  }

  const asking = element("div", "asking");
  asking.append(grubNode("brand", "ask", 48), list);
  section.append(asking, answerRow(context));
  return section;
}

function answerRow(context) {
  const node = element("div", "answer-row");
  const field = element("textarea", "field");
  field.rows = 3;
  field.placeholder = "Your answer";
  field.setAttribute("aria-label", "Your answer");

  const actions = element("div", "actions");
  actions.append(actionButton(context, "Answer", "button button-filled", clicked => {
    const answer = field.value;
    runAction(context, clicked, () => postJson(pathOf(context.instruction, "answer"), { answer }), "Thinking…");
  }));

  node.append(field, actions);
  return node;
}

// A suggestion from the Today page waits for this instruction. The box starts with the instruction's own text, then a blank
// line and the change. Sending replaces the instruction's text with what is in the box, as RedraftAsync does, so the AI
// drafts the instruction again with the change in it, not the change alone. An active instruction must be paused first.
// Returns null when no suggestion is waiting for this instruction.
export function changeSection(context) {
  const instruction = context.instruction;
  const text = waitingTextFor(instruction.id);
  if (text === "") {
    return null;
  }

  const section = element("div", "page-section");
  section.append(element("p", "section-label", "Suggested change"));
  if (instruction.status === "active") {
    section.append(element("p", "muted", "Pause the instruction first. Then the change can be sent from this page."));
    return section;
  }

  const field = element("textarea", "field");
  field.rows = 3;
  field.value = `${instruction.text}\n\nChange: ${text}`;
  field.setAttribute("aria-label", "Suggested change");

  const actions = element("div", "actions");
  actions.append(actionButton(context, "Send change", "button button-filled", clicked => {
    runAction(context, clicked, async () => {
      await postJson(pathOf(instruction, "redraft"), { text: field.value });
      clearWaiting();
    }, "Thinking…");
  }));

  section.append(field, actions);
  return section;
}
