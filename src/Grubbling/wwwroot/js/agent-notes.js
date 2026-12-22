// What an agent knows: its notes. The agent writes some, and the user writes others. The user can edit or delete any note,
// and add more up to the limit the server gives.
import { getJson, postJson, putJson, remove } from "./api.js";
import { element, problemFrom } from "./dom.js";
import { dayAndClock } from "./time.js";
import { countedBox, textButton } from "./message-controls.js";
import { noteEditor } from "./note-editor.js";

export function notesCard(agentId) {
  const card = element("section", "card notes-card");
  const header = element("div", "card-header");
  header.append(element("h2", "card-title", "What it knows"));

  const body = element("div", "card-body");
  card.append(header, body);
  showNotes({ agentId, body });
  return card;
}

// Loads the notes and draws them in the card's body. A notice, such as a failed save, goes above them.
async function showNotes(ctx, notice = null) {
  try {
    ctx.data = await getJson(notesPath(ctx.agentId));
    ctx.body.replaceChildren(...notesNodes(ctx), ...(notice ? [notice] : []));
  } catch (error) {
    ctx.body.replaceChildren(problemFrom(error));
  }
}

function notesNodes(ctx) {
  const { notes, maxNotes } = ctx.data;
  const nodes = [element("p", "muted", `${notes.length} of ${maxNotes} notes`)];
  nodes.push(...notes.map(note => noteNode(ctx, note)));
  nodes.push(addNoteNode(ctx));
  return nodes;
}

function noteNode(ctx, note) {
  const item = element("div", "note");
  item.append(
    element("p", "note-text", note.text),
    element("p", "note-meta muted", noteMeta(note)),
    noteActions(ctx, note, item)
  );

  return item;
}

// "written by the agent, 10 Nov 06:30". A note that was changed later says so.
function noteMeta(note) {
  const who = note.source === "user" ? "written by you" : "written by the agent";
  const created = dayAndClock(new Date(note.createdUtc));
  const edited = note.updatedUtc && note.updatedUtc !== note.createdUtc
    ? `, edited ${dayAndClock(new Date(note.updatedUtc))}`
    : "";

  return `${who}, ${created}${edited}`;
}

function noteActions(ctx, note, item) {
  const row = element("div", "note-actions");
  row.append(
    textButton("Edit", "button", () => editNote(ctx, note, item)),
    textButton("Delete", "button button-danger", () => deleteNote(ctx, note))
  );

  return row;
}

function editNote(ctx, note, item) {
  const editor = noteEditor(note.text, ctx.data.maxLength, {
    onSave: text => saveNote(ctx, note, text),
    onCancel: () => item.replaceWith(noteNode(ctx, note))
  });

  item.replaceChildren(editor);
}

async function saveNote(ctx, note, text) {
  try {
    await putJson(noteItemPath(ctx, note), { text });
    await showNotes(ctx);
  } catch (error) {
    await showNotes(ctx, problemFrom(error));
  }
}

async function deleteNote(ctx, note) {
  if (!window.confirm("Delete this note?")) {
    return;
  }

  try {
    await remove(noteItemPath(ctx, note));
    await showNotes(ctx);
  } catch (error) {
    await showNotes(ctx, problemFrom(error));
  }
}

// The box for a new note. Add is off when the notes are full, or when the box is empty.
function addNoteNode(ctx) {
  const { notes, maxNotes, maxLength } = ctx.data;
  const wrap = element("div", "note-add");
  if (notes.length >= maxNotes) {
    wrap.append(element("p", "form-help", "The notes are full. Delete one to add another."));
  }

  const field = countedBox({ maxLength, placeholder: "Add a note", rows: 2 });
  const add = textButton("Add", "button button-filled", () => addNote(ctx, field.box, add));
  add.disabled = true;
  field.box.addEventListener("input", () => {
    add.disabled = notes.length >= maxNotes || field.box.value.trim() === "";
  });

  const actions = element("div", "actions");
  actions.append(add);
  wrap.append(field.wrap, actions);
  return wrap;
}

async function addNote(ctx, box, add) {
  add.disabled = true;
  try {
    await postJson(notesPath(ctx.agentId), { text: box.value.trim() });
    await showNotes(ctx);
  } catch (error) {
    await showNotes(ctx, problemFrom(error));
  }
}

function notesPath(agentId) {
  return `api/agents/${encodeURIComponent(agentId)}/notes`;
}

function noteItemPath(ctx, note) {
  return `${notesPath(ctx.agentId)}/${encodeURIComponent(note.id)}`;
}
