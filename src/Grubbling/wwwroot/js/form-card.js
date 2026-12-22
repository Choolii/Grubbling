import { element, problemFrom } from "./dom.js";

// The card every settings form uses: a title, the fields, a line for the reason a save failed, and Save and Cancel.
// save() sends the form and resolves once it is saved. The Save button is disabled while it runs.
export function formCard(title, nodes, save, cancel) {
  const feedback = element("div", "card-feedback");

  const saveButton = element("button", "button button-filled", "Save");
  saveButton.type = "submit";
  const cancelButton = element("button", "button", "Cancel");
  cancelButton.type = "button";
  cancelButton.addEventListener("click", cancel);

  const actions = element("div", "actions");
  actions.append(saveButton, cancelButton);

  const form = element("form");
  form.append(...nodes, feedback, actions);
  form.addEventListener("submit", event => {
    event.preventDefault();
    submit(save, feedback, saveButton);
  });

  const body = element("div", "card-body");
  body.append(form);

  const header = element("div", "card-header");
  header.append(element("h2", "card-title", title));

  const card = element("section", "card card-wide");
  card.append(header, body);
  return card;
}

async function submit(save, feedback, saveButton) {
  feedback.replaceChildren();
  saveButton.disabled = true;
  saveButton.textContent = "Saving…";

  try {
    await save();
  } catch (error) {
    feedback.replaceChildren(problemFrom(error));
  } finally {
    saveButton.disabled = false;
    saveButton.textContent = "Save";
  }
}
