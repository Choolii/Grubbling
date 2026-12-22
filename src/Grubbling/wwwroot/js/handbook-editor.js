// The form for a handbook's name and parts. A part is picked by typing its name or id, from a list of every device in the
// home, and given a role. A new handbook starts with one empty part. Saving checks the parts on the server.
import { postJson, putJson, remove } from "./api.js";
import { button, element, problemFrom } from "./dom.js";
import { labelled, selectInput, textInput } from "./form-fields.js";
import { ROLES } from "./handbook-parts.js";

const LIST_ID = "handbook-entities";

// onSaved receives the saved handbook. handbook is null for a new one.
export function handbookEditor(handbook, devices, onSaved) {
  const form = element("form", "handbook-form");
  const name = textInput("text", handbook?.name ?? "", "Such as: Sauna heat pump");
  name.maxLength = 60;

  const parts = element("div", "handbook-form-parts");
  const startParts = handbook?.parts.length ? handbook.parts : [{ entityId: "", role: "controls" }];
  parts.append(...startParts.map(part => partRow(part)));

  const addPart = button("Add a part", () => parts.append(partRow({ entityId: "", role: "measures" })));
  const save = element("button", "button button-filled", handbook ? "Save" : "Make handbook");
  save.type = "submit";
  const cancel = button("Cancel", () => history.back());

  const actions = element("div", "handbook-form-actions");
  actions.append(save, cancel);
  if (handbook) {
    actions.append(deleteButton(handbook));
  }

  form.append(
    entityList(devices),
    labelled("Name", name),
    element("p", "form-label", "What belongs to it"),
    parts,
    addPart,
    actions);

  form.addEventListener("submit", async event => {
    event.preventDefault();
    save.disabled = true;
    try {
      const body = { name: name.value, parts: readParts(parts) };
      const saved = handbook
        ? await putJson(`api/handbooks/${encodeURIComponent(handbook.id)}`, body)
        : await postJson("api/handbooks", body);
      onSaved(saved);
    } catch (error) {
      actions.after(problemFrom(error));
      save.disabled = false;
    }
  });

  return form;
}

// One datalist for the whole form, so every part's box offers every device by name and id.
function entityList(devices) {
  const list = element("datalist");
  list.id = LIST_ID;
  for (const device of devices) {
    list.append(new Option(device.name, device.entityId));
  }

  return list;
}

function partRow(part) {
  const row = element("div", "handbook-form-part");
  const entity = textInput("text", part.entityId, "Entity, such as sensor.sauna_temperature");
  entity.setAttribute("list", LIST_ID);
  entity.dataset.part = "entity";

  const role = selectInput(ROLES.map(item => ({ value: item.value, label: item.label })), part.role);
  role.dataset.part = "role";

  const drop = button("×", () => row.remove());
  drop.setAttribute("aria-label", "Remove this part");
  row.append(entity, role, drop);
  return row;
}

// Empty boxes are left out, so an extra row does not stop the save.
function readParts(parts) {
  return [...parts.querySelectorAll(".handbook-form-part")]
    .map(row => ({
      entityId: row.querySelector('[data-part="entity"]').value.trim(),
      role: row.querySelector('[data-part="role"]').value
    }))
    .filter(part => part.entityId !== "");
}

// Asks first, since the lines go with it.
function deleteButton(handbook) {
  const drop = button("Delete handbook", async () => {
    if (!confirm(`Delete the handbook "${handbook.name}" and its ${handbook.notes.length} lines?`)) {
      return;
    }

    drop.disabled = true;
    try {
      await remove(`api/handbooks/${encodeURIComponent(handbook.id)}`);
      location.hash = "#settings/handbooks";
    } catch (error) {
      drop.after(problemFrom(error));
      drop.disabled = false;
    }
  });
  drop.classList.add("button-danger");
  return drop;
}
