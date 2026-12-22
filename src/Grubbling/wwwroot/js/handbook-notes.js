// The lines of a handbook: what to keep in mind, each with who wrote it and a button to remove it, and a box to add one.
// A line an agent suggests is added from the Home page, and then shows here with the agent's name.
import { postJson, remove } from "./api.js";
import { button, element, problemFrom } from "./dom.js";
import { showHandbooks } from "./handbooks.js";

export function notesBlock(handbook) {
  const node = element("div", "handbook-notes");
  node.append(element("h4", "handbook-notes-title", "Keep in mind"));

  if (handbook.notes.length === 0) {
    node.append(element("p", "muted", "Nothing yet. Write what you have learned about how these work together."));
  }

  node.append(...handbook.notes.map(note => noteRow(handbook, note)), addRow(handbook));
  return node;
}

function noteRow(handbook, note) {
  const row = element("div", "handbook-note");
  const text = element("div", "handbook-note-text");
  text.append(element("span", "", note.text), element("span", "handbook-note-from", note.from === "you" ? "You" : note.from));
  const drop = button("×", async () => {
    drop.disabled = true;
    try {
      await remove(`api/handbooks/${encodeURIComponent(handbook.id)}/notes/${encodeURIComponent(note.id)}`);
      await showHandbooks(handbook.id);
    } catch (error) {
      row.append(problemFrom(error));
      drop.disabled = false;
    }
  });
  drop.setAttribute("aria-label", "Remove this line");
  row.append(text, drop);
  return row;
}

function addRow(handbook) {
  const form = element("form", "handbook-add");
  const input = element("input", "field");
  input.placeholder = "Such as: Turn it on with set_hvac_mode before setting the temperature";
  input.maxLength = 300;
  const add = element("button", "button button-filled", "Add");
  add.type = "submit";
  form.append(input, add);

  form.addEventListener("submit", async event => {
    event.preventDefault();
    add.disabled = true;
    try {
      await postJson(`api/handbooks/${encodeURIComponent(handbook.id)}/notes`, { text: input.value });
      await showHandbooks(handbook.id);
    } catch (error) {
      form.after(problemFrom(error));
      add.disabled = false;
    }
  });

  return form;
}
