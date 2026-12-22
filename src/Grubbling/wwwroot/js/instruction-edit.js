// Changing an instruction in your own words. The box starts with the text you wrote, and sending it drafts the
// instruction again from the new text, with the same checks as a new one. It then waits for Activate like any draft.
// An active instruction is paused first, because the server only redrafts one that is not running, so it never runs
// half-changed.
import { postJson } from "./api.js";
import { element } from "./dom.js";
import { actionButton, pathOf, runAction } from "./instruction-actions.js";

const ACTIVE = "active";

// The Change button, and the box it opens. The box is part of the page from the start, hidden until the button is
// pressed, so the page keeps one layout.
export function editParts(context) {
  const box = editBox(context);
  box.hidden = true;

  const button = actionButton(context, "Change", "button", () => {
    box.hidden = !box.hidden;
    if (!box.hidden) {
      box.querySelector("textarea").focus();
    }
  });

  return { button, box };
}

function editBox(context) {
  const instruction = context.instruction;
  const box = element("div", "page-section");
  box.append(element("p", "section-label", "Change it"));

  const field = element("textarea", "field");
  field.rows = 4;
  field.value = instruction.text;
  field.setAttribute("aria-label", "The instruction, changed");

  const active = instruction.status === ACTIVE;
  box.append(field, element("p", "muted", helpText(active)));

  const label = active ? "Pause and draft again" : "Draft again";
  const actions = element("div", "actions");
  actions.append(actionButton(context, label, "button button-filled", clicked => {
    const text = field.value;
    runAction(context, clicked, () => sendChange(instruction, text, active), "Thinking…");
  }));

  box.append(actions);
  return box;
}

function helpText(active) {
  if (active) {
    return "It is paused first, then drafted again from your text. Read the new draft, and press Activate when it is right.";
  }

  return "It is drafted again from your text. Read the new draft, and press Activate when it is right.";
}

async function sendChange(instruction, text, active) {
  if (active) {
    await postJson(pathOf(instruction, "pause"));
  }

  await postJson(pathOf(instruction, "redraft"), { text });
}
