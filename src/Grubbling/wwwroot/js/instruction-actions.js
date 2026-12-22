// The buttons of an instruction's page. Each action sends one request, then calls what comes after it, which is normally
// reloading the page. While it runs, every button on the page is disabled, so a double click cannot send the change twice.
import { element, problemFrom } from "./dom.js";

// What one page needs to run its actions: the instruction, the reload after an action, the line for a failure, and the buttons.
export function actionContext(instruction, reload) {
  return {
    instruction,
    reload,
    feedback: element("div", "card-feedback"),
    buttons: []
  };
}

// The button is remembered by its page, so runAction can disable all of them while one change runs.
export function actionButton(context, label, className, onClick) {
  const button = element("button", className, label);
  button.type = "button";
  button.addEventListener("click", () => onClick(button));
  context.buttons.push(button);
  return button;
}

// A refusal, such as 409, stays on the page as a line under the buttons. The clicked button can show a busy label meanwhile.
// after runs when the request worked. By default that is the reload, and Delete passes the way back to the list instead.
export async function runAction(context, clicked, request, busyLabel, after = context.reload) {
  const label = clicked.textContent;
  context.feedback.replaceChildren();
  setPageDisabled(context, true);
  if (busyLabel) {
    clicked.textContent = busyLabel;
  }

  try {
    await request();
    await after();
  } catch (error) {
    context.feedback.replaceChildren(problemFrom(error));
    // Delete sits at the bottom of the page, far from this line.
    context.feedback.scrollIntoView({ block: "nearest" });
  } finally {
    clicked.textContent = label;
    setPageDisabled(context, false);
  }
}

function setPageDisabled(context, disabled) {
  for (const button of context.buttons) {
    button.disabled = disabled;
  }
}

// The id is short and made by the server. It still goes through encodeURIComponent, so it can never change the path.
export function pathOf(instruction, action) {
  const base = `api/instructions/${encodeURIComponent(instruction.id)}`;
  return action ? `${base}/${action}` : base;
}
