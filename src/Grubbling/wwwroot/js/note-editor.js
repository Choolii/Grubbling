// The box that replaces a note while it is edited, with Save and Cancel. Save is off while the text is empty.
import { element } from "./dom.js";
import { countedBox, textButton } from "./message-controls.js";

export function noteEditor(text, maxLength, { onSave, onCancel }) {
  const field = countedBox({ maxLength, placeholder: "Note", rows: 3, value: text });
  const save = textButton("Save", "button button-filled", () => onSave(field.box.value.trim()));
  const cancel = textButton("Cancel", "button", onCancel);
  save.disabled = text.trim() === "";
  field.box.addEventListener("input", () => {
    save.disabled = field.box.value.trim() === "";
  });

  const actions = element("div", "actions");
  actions.append(save, cancel);

  const editor = element("div", "note-edit");
  editor.append(field.wrap, actions);
  return editor;
}
