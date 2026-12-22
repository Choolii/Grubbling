import { element, problemFrom } from "./dom.js";

// The buttons and the result line of one row in the provider list. Provider rows and model rows both use them.

export function textButton(context, label, className, onClick) {
  const button = element("button", className, label);
  button.type = "button";
  button.addEventListener("click", () => onClick(context));
  context.buttons.push(button);
  return button;
}

// The line under a row. It is hidden until an action or a test has something to say.
export function resultLine() {
  const result = element("div", "provider-result");
  result.hidden = true;
  return result;
}

// While one action runs, every button of the row is disabled, so a second click cannot start another action.
export function setBusy(context, busy) {
  for (const button of context.buttons) {
    button.disabled = busy;
  }
}

// Runs one change, then reads the list again, which shows the new state. A failure is shown under the row.
export async function runChange(context, request) {
  context.result.hidden = true;
  setBusy(context, true);

  try {
    await request();
    await context.page.changed();
  } catch (error) {
    context.result.replaceChildren(problemFrom(error));
    context.result.hidden = false;
  } finally {
    setBusy(context, false);
  }
}
